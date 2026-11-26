using GastoGuru.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();

void ConfigureDatabase(DbContextOptionsBuilder options)
{
    string? connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    options.UseSqlServer(connectionString);
}

builder.Services.AddDbContext<AppDbContext>(ConfigureDatabase);

builder.Services.AddDefaultIdentity<IdentityUser>()
    .AddEntityFrameworkStores<AppDbContext>();

builder.Services.AddSingleton<KeywordCategorizer>();

var openAiKey = builder.Configuration["OpenAI:ApiKey"];
if (string.IsNullOrWhiteSpace(openAiKey))
    builder.Services.AddScoped<ICategorizationService, KeywordOnlyCategorizationService>();
else
    builder.Services.AddScoped<ICategorizationService, OpenAiCategorizationService>();

builder.Services.AddScoped<IInsightsService, InsightsService>();

builder.Services.AddScoped<IAskService, AskService>();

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

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();