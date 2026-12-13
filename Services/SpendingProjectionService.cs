using GastoGuru.Data;
using GastoGuru.Services;
using Microsoft.EntityFrameworkCore;

public record SpendingProjection(
    decimal MovingAverage,
    decimal PeriodSpent,
    decimal ProjectedTotal,
    decimal? Spendable,
    DateTime LastDay,
    int DaysAfterToday);

public interface ISpendingProjectionService
{
    Task<SpendingProjection?> GetAsync(string userId, CancellationToken ct = default);
}

public class SpendingProjectionService : ISpendingProjectionService
{
    private const int WindowDays = 7;

    private readonly AppDbContext _db;

    public SpendingProjectionService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<SpendingProjection?> GetAsync(string userId, CancellationToken ct = default)
    {
        var today = DateTime.Today;

        var profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        var frequency = AllowancePeriod.Normalize(profile?.AllowanceFrequency);
        if (frequency == "Daily")
            return null; // a one-day period has nothing left to project

        var resetDay = profile?.ResetDay ?? 1;
        var periodStart = AllowancePeriod.GetStart(frequency, resetDay, today);
        var nextReset = AllowancePeriod.GetNextReset(frequency, resetDay, today);
        var daysAfterToday = Math.Max(0, (nextReset.Date - today.Date).Days - 1);

        // When did this user start tracking?
        var firstExpense = await _db.Expenses
            .Where(e => e.UserId == userId)
            .MinAsync(e => (DateTime?)e.SpentOn, ct);
        if (firstExpense == null)
            return null;

        // Moving average window: the last 7 complete days (today is still in progress),
        // but never earlier than the first expense
        var windowEnd = today.Date;
        var windowStart = windowEnd.AddDays(-WindowDays);
        if (firstExpense.Value.Date > windowStart)
            windowStart = firstExpense.Value.Date;

        var windowDays = (windowEnd - windowStart).Days;
        if (windowDays < 1)
            return null; // not enough history yet

        var windowTotal = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= windowStart && e.SpentOn < windowEnd)
            .SumAsync(e => e.Amount, ct);
        var movingAverage = windowTotal / windowDays;

        var periodSpent = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= periodStart && e.SpentOn < nextReset)
            .SumAsync(e => e.Amount, ct);

        var projected = periodSpent + movingAverage * daysAfterToday;

        decimal? spendable = null;
        if (profile is { MonthlyAllowance: > 0 })
        {
            // Money moved into goals this period is not spending money anymore
            var goalNet = await _db.GoalEntries
                .Where(e => e.UserId == userId && e.CreatedAt >= periodStart && e.CreatedAt < nextReset)
                .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;

            var s = profile.MonthlyAllowance - profile.SavingsGoal - goalNet;
            if (s > 0) spendable = s;
        }

        return new SpendingProjection(movingAverage, periodSpent, projected, spendable,
            nextReset.AddDays(-1), daysAfterToday);
    }
}
