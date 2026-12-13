using System.Globalization;
using GastoGuru.Data;
using GastoGuru.Services;
using Microsoft.EntityFrameworkCore;

public interface IInsightsService
{
    Task<string> GetWeeklyInsightAsync(string userId, CancellationToken ct = default);
}

// Weekly summary built from the numbers, the SSA forecast and the budget plan.
// No generative AI: every sentence comes from a rule below, so nothing is made up.
public class InsightsService : IInsightsService
{
    private readonly AppDbContext _db;
    private readonly ISpendingProjectionService _projection;
    private readonly BudgetPlannerService _planner;

    public InsightsService(AppDbContext db, ISpendingProjectionService projection, BudgetPlannerService planner)
    {
        _db = db;
        _projection = projection;
        _planner = planner;
    }

    public async Task<string> GetWeeklyInsightAsync(string userId, CancellationToken ct = default)
    {
        var inv = CultureInfo.InvariantCulture;
        DateTime today = DateTime.Today;
        DateTime weekStart = today.AddDays(-6);
        DateTime prevStart = weekStart.AddDays(-7);
        DateTime tomorrow = today.AddDays(1);

        var twoWeeks = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= prevStart && e.SpentOn < tomorrow)
            .Select(e => new { e.Category, e.Amount, e.SpentOn })
            .ToListAsync(ct);

        var week = twoWeeks.Where(e => e.SpentOn >= weekStart).ToList();
        if (week.Count == 0)
        {
            return "You haven't logged any expenses in the last 7 days. Add some and check back for your insights!";
        }

        List<string> parts = new List<string>();
        decimal total = week.Sum(e => e.Amount);
        decimal prev = twoWeeks.Where(e => e.SpentOn < weekStart).Sum(e => e.Amount);

        string first = $"In the last 7 days you spent PHP {total.ToString("N2", inv)}, about PHP {(total / 7).ToString("N2", inv)} a day.";
        if (prev > 0)
        {
            decimal change = (total - prev) / prev * 100;
            first += change >= 0
                ? $" That is {change.ToString("N0", inv)}% more than the week before."
                : $" That is {Math.Abs(change).ToString("N0", inv)}% less than the week before. Nice!";
        }
        parts.Add(first);

        var byCategory = week.GroupBy(e => e.Category)
            .Select(g => new { Name = g.Key, Total = g.Sum(e => e.Amount) })
            .OrderByDescending(g => g.Total).ToList();
        var top = byCategory[0];
        decimal topShare = top.Total / total * 100;
        parts.Add($"{top.Name} took the biggest share at {topShare.ToString("N0", inv)}% (PHP {top.Total.ToString("N2", inv)}).");

        // Tips from simple rules
        List<string> tips = new List<string>();
        decimal Share(string name) => byCategory.Where(c => c.Name == name).Sum(c => c.Total) / total * 100;
        decimal Amount(string name) => byCategory.Where(c => c.Name == name).Sum(c => c.Total);

        if (Share("Food") >= 45)
        {
            decimal estimate = Math.Round(Amount("Food") / 7 * 2 * 0.5m / 10) * 10;
            tips.Add($"Food is more than 45% of your spending. Bringing baon twice a week could save about PHP {estimate.ToString("N0", inv)} a week (estimate from this week's data).");
        }
        if (Share("Entertainment") >= 20)
        {
            tips.Add("Entertainment is over 20% this week. Try setting a limit for it on the Budgets page.");
        }
        if (Share("Transport") >= 25)
        {
            tips.Add("Transport is high this week. Grouping errands into one trip or taking the jeep instead of a ride-hailing app can help.");
        }

        var forecast = await _projection.GetAsync(userId, ct);
        if (forecast?.Spendable != null)
        {
            decimal diff = forecast.ProjectedTotal - forecast.Spendable.Value;
            tips.Add(diff > 0
                ? $"At your current pace you will go over your budget by about PHP {diff.ToString("N0", inv)} by {forecast.LastDay.ToString("MMM d", inv)}."
                : $"At your current pace you will finish under budget by about PHP {Math.Abs(diff).ToString("N0", inv)}.");
        }

        BudgetPlan plan = await _planner.BuildAsync(userId, ct);
        var setAside = plan.Lines.Where(l => l.Kind == "Set aside").OrderByDescending(l => l.Amount).FirstOrDefault();
        if (setAside != null)
        {
            tips.Add($"Coming up: {setAside.Name}. Setting aside PHP {setAside.Amount.ToString("N0", inv)} this month keeps it from surprising you.");
        }

        var goalLine = plan.Lines.Where(l => l.Kind == "Goal").OrderByDescending(l => l.Amount).FirstOrDefault();
        if (goalLine?.GoalId != null)
        {
            var goal = await _db.Goals.FirstOrDefaultAsync(g => g.Id == goalLine.GoalId, ct);
            if (goal != null)
            {
                var p = GoalPlanner.Project(goal, goalLine.Amount, today);
                if (p.CashDate.HasValue)
                {
                    tips.Add($"Keep putting PHP {goalLine.Amount.ToString("N0", inv)} a month into {goal.Name} and you can buy it in cash by {p.CashDate.Value.ToString("MMMM yyyy", inv)}.");
                }
            }
        }

        if (tips.Count > 0)
        {
            parts.Add("Tips:\n• " + string.Join("\n• ", tips.Take(4)));
        }

        return string.Join("\n\n", parts);
    }
}
