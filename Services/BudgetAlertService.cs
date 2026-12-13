using System.Globalization;
using GastoGuru.Data;
using GastoGuru.Services;
using Microsoft.EntityFrameworkCore;

public record BudgetAlert(string Level, string Message); // Level: "warning" or "danger"

public interface IBudgetAlertService
{
    Task<List<BudgetAlert>> GetAlertsAsync(string userId, CancellationToken ct = default);
}

public class BudgetAlertService : IBudgetAlertService
{
    private const decimal WarnAt = 0.80m;   // warn at 80%
    private const decimal OverAt = 1.00m;   // danger at 100%

    private readonly AppDbContext _db;

    public BudgetAlertService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<BudgetAlert>> GetAlertsAsync(string userId, CancellationToken ct = default)
    {
        var alerts = new List<BudgetAlert>();

        var overall = await GetOverallAlertAsync(userId, ct);
        if (overall != null)
            alerts.Add(overall);

        alerts.AddRange(await GetCategoryAlertsAsync(userId, ct));
        return alerts;
    }

    private async Task<BudgetAlert?> GetOverallAlertAsync(string userId, CancellationToken ct)
    {
        var inv = CultureInfo.InvariantCulture;
        var today = DateTime.Today;

        var profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile == null || profile.MonthlyAllowance <= 0)
            return null; // no allowance set, nothing to compare against

        // Same formula as the dashboard: allowance minus the savings goal
        var spendable = profile.MonthlyAllowance - profile.SavingsGoal;
        if (spendable <= 0)
            return null;

        // The allowance period follows the user's Daily, Weekly, Twice a month or Monthly setting
        var frequency = AllowancePeriod.Normalize(profile.AllowanceFrequency);
        var periodStart = AllowancePeriod.GetStart(frequency, profile.ResetDay, today);
        var periodEnd = AllowancePeriod.GetNextReset(frequency, profile.ResetDay, today);

        var periodPhrase = "for this month";
        if (frequency == "Daily")
            periodPhrase = "for today";
        else if (frequency == "Weekly")
            periodPhrase = "for this week";
        else if (frequency == AllowancePeriod.SemiMonth)
            periodPhrase = "for this cutoff";

        var periodSpent = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= periodStart && e.SpentOn < periodEnd)
            .SumAsync(e => e.Amount, ct);

        // Money moved into goals this period (minus money taken back) is not spending money anymore
        var goalNet = await _db.GoalEntries
            .Where(e => e.UserId == userId && e.CreatedAt >= periodStart && e.CreatedAt < periodEnd)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;
        periodSpent += goalNet;

        var used = periodSpent / spendable;

        if (used >= OverAt)
        {
            var over = periodSpent - spendable;
            return new BudgetAlert("danger",
                $"You've used up your spendable budget {periodPhrase}{(goalNet > 0 ? " (including money moved to goals)" : "")}. You're PHP {over.ToString("N2", inv)} over, which eats into your savings goal.");
        }

        if (used >= WarnAt)
        {
            var left = spendable - periodSpent;
            return new BudgetAlert("warning",
                $"Heads up: you've used {(used * 100).ToString("N0", inv)}% of your spendable budget. Only PHP {left.ToString("N2", inv)} left {periodPhrase}.");
        }

        return null;
    }

    private async Task<List<BudgetAlert>> GetCategoryAlertsAsync(string userId, CancellationToken ct)
    {
        var alerts = new List<BudgetAlert>();
        var inv = CultureInfo.InvariantCulture;

        // Only categories where the user set a limit
        var limits = await _db.CategoryBudgets
            .Where(b => b.UserId == userId && b.LimitAmount > 0)
            .ToListAsync(ct);
        if (limits.Count == 0)
            return alerts;

        // Category limits are monthly (the Budgets page shows the calendar month)
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var nextMonth = monthStart.AddMonths(1);

        var expenses = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= monthStart && e.SpentOn < nextMonth)
            .Select(e => new { e.Category, e.Amount })
            .ToListAsync(ct);

        var spentByCategory = expenses
            .GroupBy(e => e.Category, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(e => e.Amount), StringComparer.OrdinalIgnoreCase);

        foreach (var limit in limits.OrderBy(l => l.CategoryName))
        {
            spentByCategory.TryGetValue(limit.CategoryName, out var spent);
            var used = spent / limit.LimitAmount;

            if (used >= OverAt)
            {
                var over = spent - limit.LimitAmount;
                alerts.Add(new BudgetAlert("danger",
                    $"{limit.CategoryName}: you've passed your PHP {limit.LimitAmount.ToString("N2", inv)} limit this month. You're PHP {over.ToString("N2", inv)} over."));
            }
            else if (used >= WarnAt)
            {
                var left = limit.LimitAmount - spent;
                alerts.Add(new BudgetAlert("warning",
                    $"{limit.CategoryName}: you've used {(used * 100).ToString("N0", inv)}% of your PHP {limit.LimitAmount.ToString("N2", inv)} limit. Only PHP {left.ToString("N2", inv)} left this month."));
            }
        }

        return alerts;
    }
}
