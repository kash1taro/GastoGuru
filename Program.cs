using GastoGuru.Data;
using GastoGuru.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Threading.RateLimiting;
using static System.Runtime.InteropServices.JavaScript.JSType;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();
builder.Services.AddHttpContextAccessor();

void ConfigureDatabase(DbContextOptionsBuilder options)
{
    string? connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(
        maxRetryCount: 5,
        maxRetryDelay: TimeSpan.FromSeconds(10),
        errorNumbersToAdd: null));
}

builder.Services.AddDbContext<AppDbContext>(ConfigureDatabase);
builder.Services.AddScoped<CategoryService>();

builder.Services.AddDefaultIdentity<IdentityUser>()
    .AddEntityFrameworkStores<AppDbContext>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

// ---------- Trained models (ML.NET), no generative AI ----------
builder.Services.AddSingleton<KeywordCategorizer>();
builder.Services.AddSingleton<ExpenseCategoryModel>();      // expense text classifier, trained at startup
builder.Services.AddSingleton<IntentModel>();               // question intent classifier for Ask GastoGuru
builder.Services.AddSingleton<SpendingForecaster>();        // SSA time-series forecaster
builder.Services.AddScoped<ICategorizationService, MlCategorizationService>();
builder.Services.AddScoped<BudgetPlannerService>();

builder.Services.AddScoped<IInsightsService, InsightsService>();
builder.Services.AddScoped<IAskService, AskService>();
builder.Services.AddScoped<IBudgetAlertService, BudgetAlertService>();
builder.Services.AddScoped<ISpendingProjectionService, SpendingProjectionService>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("ai", httpContext =>
    {
        var key = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? httpContext.Connection.RemoteIpAddress?.ToString()
                  ?? "anonymous";

        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });

    options.OnRejected = (context, ct) =>
    {
        if (context.HttpContext.Request.Path.StartsWithSegments("/api"))
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return ValueTask.CompletedTask;
        }

        context.HttpContext.Response.Redirect("/Busy");
        return ValueTask.CompletedTask;
    };
});

var app = builder.Build();

// Train the expense model once at startup (takes a few seconds)
app.Services.GetRequiredService<ExpenseCategoryModel>().EnsureTrained();
app.Services.GetRequiredService<IntentModel>().EnsureTrained();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();

var api = app.MapGroup("/api").RequireAuthorization();

api.MapGet("/expenses", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
{
    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    var items = await db.Expenses
        .Where(e => e.UserId == userId)
        .OrderByDescending(e => e.SpentOn).ThenByDescending(e => e.Id)
        .Select(e => new { e.Id, e.Amount, e.Note, e.Category, Date = e.SpentOn })
        .ToListAsync(ct);
    return Results.Ok(items);
});

api.MapPost("/categorize", async (CategorizeRequest request, ClaimsPrincipal user,
    ICategorizationService categorizer, CategoryService categories, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Note) || request.Note.Length > 200)
        return Results.BadRequest(new { error = "Note is required and must be 200 characters or less." });

    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    var names = categories.GetNames(userId);
    var category = await categorizer.CategorizeAsync(request.Note, names, ct);
    return Results.Ok(new { note = request.Note, category });
}).RequireRateLimiting("ai");

// Shows the top 3 guesses of the trained model, handy for demos and testing in Postman
api.MapGet("/model/predict", (string note, ExpenseCategoryModel model) =>
{
    var top = model.Predict(note).Take(3).Select(p => new { category = p.Key, probability = Math.Round(p.Value, 3) });
    return Results.Ok(new { note, cleaned = ExpenseCategoryModel.Clean(note), top, testAccuracy = Math.Round(model.Accuracy, 3) });
});

app.Run();

public record CategorizeRequest(string Note);
