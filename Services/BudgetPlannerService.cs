using System.Globalization;
using GastoGuru.Data;
using GastoGuru.Models;
using Microsoft.EntityFrameworkCore;

namespace GastoGuru.Services;

public class PlanLine
{
    public string Kind { get; set; } = string.Empty;   // Essential, Planned need, Set aside, Goal, Savings, Flexible
    public string Name { get; set; } = string.Empty;   // what the user sees: category, need or goal name
    public string Category { get; set; } = string.Empty; // the category whose monthly limit this line adds to
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public bool IsCategoryLimit { get; set; }          // true = becomes a monthly limit on the Budgets page
    public int? GoalId { get; set; }
}

public record SpikeSuggestion(string Category, int Month, decimal Typical);

public class BudgetPlan
{
    public DateTime Month { get; set; }
    public bool HasIncome { get; set; }
    public decimal MonthlyIncome { get; set; }
    public string IncomeType { get; set; } = "Allowance";
    public string FrequencyLabel { get; set; } = "Monthly";
    public decimal Shortfall { get; set; }
    public List<PlanLine> Lines { get; set; } = new List<PlanLine>();
    public List<string> Notes { get; set; } = new List<string>();
    public List<SpikeSuggestion> Suggestions { get; set; } = new List<SpikeSuggestion>();

    public decimal Total(string kind) => Lines.Where(l => l.Kind == kind).Sum(l => l.Amount);
    public decimal GoalAmount(int goalId) => Lines.Where(l => l.GoalId == goalId).Sum(l => l.Amount);
}

// Builds a monthly budget from:
//  - the SSA forecast of each everyday category (Food and Transport always come first),
//  - the user's planned needs (school supplies in August, etc.) and spikes found in past years,
//  - the user's goals, by priority.
public class BudgetPlannerService
{
    // Categories that are needed every day and are never cut
    public static readonly string[] Essentials = { "Food", "Transport", "Load/Internet", "Bills", "Personal Needs" };

    // Bought now and then (rent, load, toiletries), not every day. A daily forecast would multiply
    // one purchase by 30, so these use monthly totals instead.
    private static readonly string[] Lumpy = { "Bills", "Load/Internet", "Personal Needs" };

    // Used only when there is no history yet (share of monthly income)
    private static readonly Dictionary<string, decimal> StarterShare = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Food"] = 0.35m,
        ["Transport"] = 0.12m,
        ["Load/Internet"] = 0.04m
    };

    private const decimal SafetyBuffer = 1.10m;   // +10% on predicted essentials
    private const decimal GoalShare = 0.60m;      // 60% of what is left goes to goals

    private readonly AppDbContext _db;
    private readonly CategoryService _categories;
    private readonly SpendingForecaster _forecaster;

    public BudgetPlannerService(AppDbContext db, CategoryService categories, SpendingForecaster forecaster)
    {
        _db = db;
        _categories = categories;
        _forecaster = forecaster;
    }

    public async Task<BudgetPlan> BuildAsync(string userId, CancellationToken ct = default)
    {
        var inv = CultureInfo.InvariantCulture;
        DateTime today = DateTime.Today;
        DateTime monthStart = new DateTime(today.Year, today.Month, 1);
        int daysInMonth = DateTime.DaysInMonth(today.Year, today.Month);

        BudgetPlan plan = new BudgetPlan { Month = monthStart };

        UserProfile? profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        string frequency = AllowancePeriod.Normalize(profile?.AllowanceFrequency);
        plan.FrequencyLabel = AllowancePeriod.Label(frequency);
        plan.IncomeType = string.IsNullOrEmpty(profile?.IncomeType) ? "Allowance" : profile.IncomeType;
        plan.MonthlyIncome = AllowancePeriod.ToMonthly(profile?.MonthlyAllowance ?? 0, frequency);
        plan.HasIncome = plan.MonthlyIncome > 0;

        List<string> names = _categories.GetNames(userId);
        decimal income = plan.MonthlyIncome;

        // ---------- History ----------
        DateTime yearAgo = monthStart.AddMonths(-12);
        var history = await _db.Expenses
            .Where(e => e.UserId == userId && e.SpentOn >= yearAgo && e.SpentOn < today)
            .Select(e => new { e.Category, e.Amount, e.SpentOn })
            .ToListAsync(ct);

        DateTime seriesStart = today.AddDays(-90);
        if (history.Count > 0 && history.Min(h => h.SpentOn).Date > seriesStart)
        {
            seriesStart = history.Min(h => h.SpentOn).Date;
        }
        int seriesDays = Math.Max(0, (today - seriesStart).Days);

        List<decimal> DailySeries(string category)
        {
            var byDay = history
                .Where(h => h.SpentOn >= seriesStart && string.Equals(h.Category, category, StringComparison.OrdinalIgnoreCase))
                .GroupBy(h => h.SpentOn.Date)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
            var list = new List<decimal>();
            for (int i = 0; i < seriesDays; i++)
            {
                list.Add(byDay.TryGetValue(seriesStart.AddDays(i), out var v) ? v : 0m);
            }
            return list;
        }

        // ---------- 1. Essentials ----------
        foreach (string category in Essentials)
        {
            string? name = names.FirstOrDefault(n => string.Equals(n, category, StringComparison.OrdinalIgnoreCase));
            if (name == null) continue;

            decimal amount = 0;
            string reason = string.Empty;

            if (Lumpy.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                var monthTotals = history
                    .Where(h => string.Equals(h.Category, name, StringComparison.OrdinalIgnoreCase))
                    .GroupBy(h => new DateTime(h.SpentOn.Year, h.SpentOn.Month, 1))
                    .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

                var pastMonths = Enumerable.Range(1, 3)
                    .Select(k => monthStart.AddMonths(-k))
                    .Where(m => monthTotals.ContainsKey(m))
                    .Select(m => monthTotals[m])
                    .ToList();

                if (pastMonths.Count > 0)
                {
                    amount = pastMonths.Average();
                    reason = $"Usually about PHP {amount.ToString("N0", inv)} a month (average of your last {pastMonths.Count} month(s) with spending).";
                }
                else if (monthTotals.TryGetValue(monthStart, out var soFar) && soFar > 0)
                {
                    amount = soFar;
                    reason = $"You already spent PHP {soFar.ToString("N0", inv)} on this so far this month. That is used as the monthly amount until there is more history.";
                }
            }
            else
            {
                SeriesForecast f = _forecaster.Forecast(DailySeries(name), daysInMonth);
                if (f.Total > 0)
                {
                    amount = f.Total * SafetyBuffer;
                    reason = $"{f.Method} predicts about PHP {f.Total.ToString("N0", inv)} this month, plus a 10% safety buffer.";
                }
            }

            if (amount <= 0 && StarterShare.TryGetValue(name, out var share) && income > 0)
            {
                amount = income * share;
                reason = $"No history yet, so it starts at {(share * 100).ToString("N0", inv)}% of your income. It adjusts once you log expenses.";
            }

            if (amount <= 0) continue;

            plan.Lines.Add(new PlanLine { Kind = "Essential", Name = name, Category = name, Amount = RoundUp10(amount), Reason = reason, IsCategoryLimit = true });
        }

        // ---------- 2. Planned needs ----------
        var events = await _db.PlannedEvents.Where(e => e.UserId == userId).ToListAsync(ct);
        foreach (PlannedEvent ev in events.Where(e => e.EstimatedAmount > 0))
        {
            int monthsUntil = (ev.Month - today.Month + 12) % 12;
            string category = names.FirstOrDefault(n => string.Equals(n, ev.CategoryName, StringComparison.OrdinalIgnoreCase)) ?? "Others";
            string monthName = CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(ev.Month);

            if (monthsUntil == 0)
            {
                plan.Lines.Add(new PlanLine
                {
                    Kind = "Planned need",
                    Name = ev.Name,
                    Category = category,
                    Amount = RoundUp10(ev.EstimatedAmount),
                    IsCategoryLimit = true,
                    Reason = $"Due this month. Added to your {category} limit."
                });
            }
            else if (monthsUntil <= 6)
            {
                plan.Lines.Add(new PlanLine
                {
                    Kind = "Set aside",
                    Name = ev.Name,
                    Amount = RoundUp10(ev.EstimatedAmount / (monthsUntil + 1)),
                    Reason = $"PHP {ev.EstimatedAmount.ToString("N0", inv)} needed in {monthName}. Saving a little each month so it is ready."
                });
            }
        }

        // Spikes in past years that the user has not planned for yet
        var monthly = history
            .GroupBy(h => new { h.Category, h.SpentOn.Year, h.SpentOn.Month })
            .Select(g => new { g.Key.Category, g.Key.Month, Total = g.Sum(x => x.Amount) })
            .ToList();
        foreach (var group in monthly.GroupBy(m => m.Category))
        {
            var totals = group.Select(g => g.Total).OrderBy(t => t).ToList();
            if (totals.Count < 3) continue;
            decimal median = totals[totals.Count / 2];
            foreach (var m in group.Where(g => g.Total > Math.Max(median * 2, 500)))
            {
                bool planned = events.Any(e => e.Month == m.Month && string.Equals(e.CategoryName, m.Category, StringComparison.OrdinalIgnoreCase));
                if (!planned && !plan.Suggestions.Any(s => s.Category == m.Category && s.Month == m.Month))
                {
                    plan.Suggestions.Add(new SpikeSuggestion(m.Category, m.Month, RoundUp10(m.Total)));
                }
            }
        }

        // ---------- 3. Savings goal from the profile ----------
        decimal savings = AllowancePeriod.ToMonthly(profile?.SavingsGoal ?? 0, frequency);
        if (savings > 0)
        {
            plan.Lines.Add(new PlanLine { Kind = "Savings", Name = "Savings goal", Amount = savings, Reason = "The savings goal you set on your profile." });
        }

        if (!plan.HasIncome)
        {
            plan.Notes.Add("Set your allowance or salary first so the plan can be measured against your income.");
            return plan;
        }

        decimal left = income - plan.Lines.Sum(l => l.Amount);
        if (left < 0)
        {
            plan.Shortfall = -left;
            plan.Notes.Add($"Your everyday needs and planned needs are PHP {plan.Shortfall.ToString("N0", inv)} more than your income. Goals are paused this month; try to lower Food or Transport first.");
            return plan;
        }

        // ---------- 4. Goals ----------
        var goals = await _db.Goals.Where(g => g.UserId == userId).ToListAsync(ct);
        var active = goals.Where(g => GoalPlanner.StillNeeded(g) > 0).ToList();
        decimal goalPool = active.Count > 0 ? left * GoalShare : 0;
        decimal given = 0;

        if (active.Count > 0)
        {
            Dictionary<int, decimal> share = new Dictionary<int, decimal>();
            decimal pool = goalPool;
            var open = active.ToList();
            for (int round = 0; round < 3 && pool > 1 && open.Count > 0; round++)
            {
                int weights = open.Sum(g => Weight(g));
                var next = new List<Goal>();
                decimal spent = 0;
                foreach (Goal g in open)
                {
                    decimal already = share.TryGetValue(g.Id, out var a) ? a : 0;
                    decimal cap = GoalPlanner.StillNeeded(g) - already;
                    decimal part = Math.Min(cap, pool * Weight(g) / weights);
                    share[g.Id] = already + part;
                    spent += part;
                    if (part < cap) next.Add(g);
                }
                pool -= spent;
                open = next;
            }

            foreach (Goal g in active)
            {
                decimal amount = Math.Floor((share.TryGetValue(g.Id, out var s) ? s : 0) / 10) * 10;
                if (amount <= 0) continue;
                given += amount;
                string how = g.PaymentType == "Installment" && g.SavedSoFar >= g.DownPayment
                    ? "monthly installment payment"
                    : g.PaymentType == "Installment" ? "saving for the down payment" : "saving to pay in cash";
                plan.Lines.Add(new PlanLine
                {
                    Kind = "Goal",
                    Name = g.Name,
                    Amount = amount,
                    GoalId = g.Id,
                    Reason = $"{PriorityText(g.Priority)} priority, {how}."
                });
            }
        }

        // ---------- 5. Flexible spending for the other categories ----------
        decimal flexible = left - given;
        var wants = names.Where(n => !Essentials.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
        var pastWants = history
            .Where(h => h.SpentOn >= today.AddDays(-90) && wants.Contains(h.Category, StringComparer.OrdinalIgnoreCase))
            .GroupBy(h => h.Category)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount), StringComparer.OrdinalIgnoreCase);
        decimal pastTotal = pastWants.Values.Sum();

        foreach (string w in wants)
        {
            decimal part;
            if (pastTotal > 0)
            {
                part = flexible * (pastWants.TryGetValue(w, out var v) ? v : 0) / pastTotal;
            }
            else
            {
                part = (w == "Entertainment" || w == "Others") ? flexible / 2 : 0;
            }
            part = Math.Floor(part / 10) * 10;
            if (part <= 0) continue;
            plan.Lines.Add(new PlanLine
            {
                Kind = "Flexible",
                Name = w,
                Category = w,
                Amount = part,
                IsCategoryLimit = true,
                Reason = pastTotal > 0 ? "Split by how you usually spend on non-essentials." : "What is left after needs and goals."
            });
        }

        return plan;
    }

    // Monthly limits per category, ready to save as CategoryBudgets
    public static Dictionary<string, decimal> ToCategoryLimits(BudgetPlan plan)
    {
        return plan.Lines
            .Where(l => l.IsCategoryLimit)
            .GroupBy(l => l.Category, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Amount), StringComparer.OrdinalIgnoreCase);
    }

    private static int Weight(Goal g) => g.Priority == 1 ? 3 : g.Priority == 3 ? 1 : 2;
    private static string PriorityText(int p) => p == 1 ? "High" : p == 3 ? "Low" : "Normal";
    private static decimal RoundUp10(decimal v) => Math.Ceiling(v / 10) * 10;
}