using System.Globalization;
using System.Text;
using GastoGuru.Data;
using GastoGuru.Services;
using Microsoft.EntityFrameworkCore;
using OpenAI.Chat;

public interface IInsightsService
{
    Task<string> GetWeeklyInsightAsync(string userId, CancellationToken ct = default);
}

public class InsightsService : IInsightsService
{
    private readonly AppDbContext _db;
    private readonly ChatClient? _chat;
    private readonly ILogger<InsightsService> _logger;
    private readonly ISpendingProjectionService _projection;

    public InsightsService(AppDbContext db, IConfiguration config, ILogger<InsightsService> logger,
        ISpendingProjectionService projection)
    {
        _db = db;
        _logger = logger;
        _projection = projection;

        var apiKey = config["OpenAI:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
            _chat = new ChatClient("gpt-4o-mini", apiKey);
    }

    public async Task<string> GetWeeklyInsightAsync(string userId, CancellationToken ct = default)
    {
        var today = DateTime.Today;
        var weekStart = today.AddDays(-6);
        var tomorrow = today.AddDays(1);

        var weekExpenses = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= weekStart && e.SpentOn < tomorrow)
            .ToListAsync(ct);

        if (weekExpenses.Count == 0)
            return "You haven't logged any expenses in the last 7 days. Add some and check back for your insights!";

        var profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);

        // The allowance period follows the user's Daily, Weekly or Monthly setting
        var frequency = AllowancePeriod.Normalize(profile?.AllowanceFrequency);
        var resetDay = profile?.ResetDay ?? 1;
        var periodStart = AllowancePeriod.GetStart(frequency, resetDay, today);
        var periodEnd = AllowancePeriod.GetNextReset(frequency, resetDay, today);

        var periodWord = frequency == "Daily" ? "today"
                       : frequency == "Weekly" ? "this week"
                       : "this month";

        var periodSpent = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= periodStart && e.SpentOn < periodEnd)
            .SumAsync(e => e.Amount, ct);

        // Do the math in C#, not in the AI
        var weekTotal = weekExpenses.Sum(e => e.Amount);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();

        sb.AppendLine($"Last 7 days total spent: PHP {weekTotal.ToString("N2", inv)}");
        sb.AppendLine($"Daily average: PHP {(weekTotal / 7).ToString("N2", inv)}");
        sb.AppendLine("Spending by category (last 7 days):");
        foreach (var g in weekExpenses.GroupBy(e => e.Category).OrderByDescending(g => g.Sum(e => e.Amount)))
        {
            var amount = g.Sum(e => e.Amount);
            var pct = weekTotal == 0 ? 0 : amount / weekTotal * 100;
            sb.AppendLine($"- {g.Key}: PHP {amount.ToString("N2", inv)} ({pct.ToString("N0", inv)}%)");
        }

        if (profile is { MonthlyAllowance: > 0 })
        {
            var daysLeft = (periodEnd.Date - today.Date).Days; // including today
            sb.AppendLine($"{frequency} allowance: PHP {profile.MonthlyAllowance.ToString("N2", inv)}");
            sb.AppendLine($"Spent {periodWord} so far: PHP {periodSpent.ToString("N2", inv)}");
            sb.AppendLine($"Remaining to spend {periodWord} (after setting aside the savings goal): PHP {(profile.MonthlyAllowance - profile.SavingsGoal - periodSpent).ToString("N2", inv)}");
            sb.AppendLine($"Days left in this allowance period (including today): {daysLeft}");
        }
        if (profile is { SavingsGoal: > 0 })
            sb.AppendLine($"{frequency} savings goal: PHP {profile.SavingsGoal.ToString("N2", inv)}");

        var forecast = await _projection.GetAsync(userId, ct);
        if (forecast != null)
        {
            sb.AppendLine($"Forecast: at the recent pace of PHP {forecast.MovingAverage.ToString("N2", inv)} per day (7-day moving average), total spending by {forecast.LastDay.ToString("MMM d", inv)} will be about PHP {forecast.ProjectedTotal.ToString("N2", inv)}.");
            if (forecast.Spendable.HasValue)
            {
                var diff = forecast.ProjectedTotal - forecast.Spendable.Value;
                sb.AppendLine($"The forecast is {(diff > 0 ? "over" : "under")} the spendable budget (PHP {forecast.Spendable.Value.ToString("N2", inv)}) by PHP {Math.Abs(diff).ToString("N2", inv)}.");
            }
        }

        var summary = sb.ToString();

        // No key on this computer: return the plain numbers
        if (_chat == null) return summary;

        try
        {
            var messages = new ChatMessage[]
            {
                new SystemChatMessage(
                    "You are GastoGuru, a friendly budgeting coach for Filipino college students. " +
                    "Write a short weekly spending summary in warm, plain English (light Taglish is okay). " +
                    "Use ONLY the numbers provided and never invent amounts. " +
                    "Write 3 to 4 sentences about the spending pattern, then give 2 specific, realistic tips. " +
                    "If you estimate savings, say it is an estimate based on this week's data. " +
                    "Use PHP for money."),
                new UserChatMessage(summary)
            };

            ChatCompletion result = await _chat.CompleteChatAsync(messages, cancellationToken: ct);
            return result.Content[0].Text;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OpenAI insights failed for user {UserId}", userId);
            return summary; // still show something useful
        }
    }
}