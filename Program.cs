using GastoGuru.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();

void ConfigureDatabase(DbContextOptionsBuilder options)
{
    string? connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(
        maxRetryCount: 5,
        maxRetryDelay: TimeSpan.FromSeconds(10),
        errorNumbersToAdd: null));
}

builder.Services.AddDbContext<AppDbContext>(ConfigureDatabase);
builder.Services.AddScoped<GastoGuru.Services.CategoryService>();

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

builder.Services.AddSingleton<KeywordCategorizer>();

var openAiKey = builder.Configuration["OpenAI:ApiKey"];
if (string.IsNullOrWhiteSpace(openAiKey))
    builder.Services.AddScoped<ICategorizationService, KeywordOnlyCategorizationService>();
else
    builder.Services.AddScoped<ICategorizationService, OpenAiCategorizationService>();

builder.Services.AddScoped<IInsightsService, InsightsService>();

builder.Services.AddScoped<IAskService, AskService>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // One bucket per logged-in user, shared by the Insights and Ask pages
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

builder.Services.AddScoped<IBudgetAlertService, BudgetAlertService>();

builder.Services.AddScoped<ISpendingProjectionService, SpendingProjectionService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}


app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

var api = app.MapGroup("/api").RequireAuthorization();

api.MapGet("/expenses", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
{
    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    // Only THIS user's expenses
    var items = await db.Expenses
        .Where(e => e.UserId == userId)
        .OrderByDescending(e => e.SpentOn).ThenByDescending(e => e.Id)
        .Select(e => new { e.Id, e.Amount, e.Note, e.Category, Date = e.SpentOn })
        .ToListAsync(ct);

    return Results.Ok(items);
});

api.MapPost("/categorize", async (CategorizeRequest request, ClaimsPrincipal user,
    ICategorizationService categorizer, GastoGuru.Services.CategoryService categories,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Note) || request.Note.Length > 200)
        return Results.BadRequest(new { error = "Note is required and must be 200 characters or less." });

    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    var names = categories.GetNames(userId);
    var category = await categorizer.CategorizeAsync(request.Note, names, ct);

    return Results.Ok(new { note = request.Note, category });
}).RequireRateLimiting("ai");

app.Run();

public record CategorizeRequest(string Note);