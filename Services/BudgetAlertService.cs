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
    private const decimal WarnAt = 0.80m;   // warn at 80% of the spendable budget
    private const decimal OverAt = 1.00m;   // danger at 100%

    private readonly AppDbContext _db;

    public BudgetAlertService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<BudgetAlert>> GetAlertsAsync(string userId, CancellationToken ct = default)
    {
        var alerts = new List<BudgetAlert>();
        var inv = CultureInfo.InvariantCulture;

        var today = DateTime.Today;

        var profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile == null || profile.MonthlyAllowance <= 0)
            return alerts; // no allowance set, nothing to compare against

        // Same formula as the dashboard: allowance minus the savings goal
        var spendable = profile.MonthlyAllowance - profile.SavingsGoal;
        if (spendable <= 0)
            return alerts;

        // The allowance period follows the user's Daily, Weekly or Monthly setting
        var frequency = AllowancePeriod.Normalize(profile.AllowanceFrequency);
        var periodStart = AllowancePeriod.GetStart(frequency, profile.ResetDay, today);
        var periodEnd = AllowancePeriod.GetNextReset(frequency, profile.ResetDay, today);

        var periodPhrase = "for this month";
        if (frequency == "Daily")
            periodPhrase = "for today";
        else if (frequency == "Weekly")
            periodPhrase = "for this week";

        var periodSpent = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= periodStart && e.SpentOn < periodEnd)
            .SumAsync(e => e.Amount, ct);

        var used = periodSpent / spendable;

        if (used >= OverAt)
        {
            var over = periodSpent - spendable;
            alerts.Add(new BudgetAlert("danger",
                $"You've used up your spendable budget {periodPhrase}. You're PHP {over.ToString("N2", inv)} over, which eats into your savings goal."));
        }
        else if (used >= WarnAt)
        {
            var left = spendable - periodSpent;
            alerts.Add(new BudgetAlert("warning",
                $"Heads up: you've used {(used * 100).ToString("N0", inv)}% of your spendable budget. Only PHP {left.ToString("N2", inv)} left {periodPhrase}."));
        }

        return alerts;
    }
}

