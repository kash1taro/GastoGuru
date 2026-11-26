using System.Globalization;
using GastoGuru.Data;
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
        var tomorrow = today.AddDays(1);
        var monthStart = new DateTime(today.Year, today.Month, 1);

        var profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile == null || profile.MonthlyAllowance <= 0)
            return alerts; // no allowance set, nothing to compare against

        // Same formula as the dashboard: allowance minus the savings goal
        var spendable = profile.MonthlyAllowance - profile.SavingsGoal;
        if (spendable <= 0)
            return alerts;

        var monthSpent = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= monthStart && e.SpentOn < tomorrow)
            .SumAsync(e => e.Amount, ct);

        var used = monthSpent / spendable;

        if (used >= OverAt)
        {
            var over = monthSpent - spendable;
            alerts.Add(new BudgetAlert("danger",
                $"You've used up your spendable budget for this month. You're PHP {over.ToString("N2", inv)} over, which eats into your savings goal."));
        }
        else if (used >= WarnAt)
        {
            var left = spendable - monthSpent;
            alerts.Add(new BudgetAlert("warning",
                $"Heads up: you've used {(used * 100).ToString("N0", inv)}% of your spendable budget. Only PHP {left.ToString("N2", inv)} left this month."));
        }

        return alerts;
    }
}