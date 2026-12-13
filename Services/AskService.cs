using System.Globalization;
using System.Text.RegularExpressions;
using GastoGuru.Data;
using GastoGuru.Models;
using GastoGuru.Services;
using Microsoft.EntityFrameworkCore;

public record AskResult(string Text, string IntentLabel, float Confidence, bool Understood);

public interface IAskService
{
    Task<AskResult> AskAsync(string userId, string question, CancellationToken ct = default);
}

// 1) The trained IntentModel decides what the question is about.
// 2) Small rules pick out an amount, a category and a goal name from the question.
// 3) C# reads the user's own data and writes the answer, so every number is exact.
public class AskService : IAskService
{
    private const float MinConfidence = 0.40f;

    private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Food"] = new[] { "food", "foods", "pagkain", "kaon", "kain", "meals", "meal", "ulam", "groceries" },
        ["Transport"] = new[] { "transportation", "transport", "pamasahe", "pasahe", "fare", "plete", "commute", "biyahe", "jeep" },
        ["School Supplies"] = new[] { "school supplies", "supplies", "school", "eskwela", "iskwela", "printing" },
        ["Load/Internet"] = new[] { "load/internet", "internet", "load", "data", "wifi" },
        ["Entertainment"] = new[] { "entertainment", "gala", "games", "movies", "fun" },
        ["Bills"] = new[] { "bills", "bill", "rent", "tuition", "kuryente" },
        ["Personal Needs"] = new[] { "personal needs", "personal", "toiletries", "hygiene" },
        ["Others"] = new[] { "others" },
    };

    private static readonly Dictionary<string, string> Labels = new()
    {
        ["allowance_left"] = "Allowance left",
        ["can_afford"] = "Can I afford it?",
        ["top_spending"] = "Top spending",
        ["category_spending"] = "Spending on a category",
        ["spent_so_far"] = "Spent so far",
        ["goal_progress"] = "Goal progress",
        ["upcoming_needs"] = "Upcoming needs",
        ["daily_limit"] = "Daily limit",
        ["help"] = "Help",
        ["unknown"] = "Not about your budget",
    };

    private const string HelpText =
        "I can answer questions about your own budget:\n" +
        "• How much allowance do I have left?\n" +
        "• Can I still afford PHP 500 this week?\n" +
        "• Where did most of my money go?\n" +
        "• How much did I spend on Food?\n" +
        "• How much can I spend per day?\n" +
        "• When can I buy my laptop?\n" +
        "• What expenses are coming up?";

    private readonly AppDbContext _db;
    private readonly IntentModel _intent;
    private readonly BudgetPlannerService _planner;
    private readonly CategoryService _categories;

    public AskService(AppDbContext db, IntentModel intent, BudgetPlannerService planner, CategoryService categories)
    {
        _db = db;
        _intent = intent;
        _planner = planner;
        _categories = categories;
    }

    public async Task<AskResult> AskAsync(string userId, string question, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            return new AskResult("Type a question first, like \"Can I still afford PHP 500 this week?\"", "Help", 1f, true);
        }

        question = question.Trim();
        if (question.Length > 300) question = question[..300];

        List<string> categoryNames = _categories.GetNames(userId);
        List<Goal> goals = await _db.Goals.Where(g => g.UserId == userId).OrderBy(g => g.Priority).ThenBy(g => g.Id).ToListAsync(ct);

        // Pick out the category and goal the user mentioned, then hide them from the classifier
        // (it sees the words "cat" and "goal", so custom category and goal names work too).
        string forModel = question;
        (string? category, string? categoryText) = FindCategory(question, categoryNames);
        if (categoryText != null) forModel = ReplaceFirst(forModel, categoryText, "cat");
        (Goal? goal, string? goalText) = FindGoal(question, goals);
        if (goalText != null) forModel = ReplaceFirst(forModel, goalText, "goal");

        // Nothing but numbers and symbols (like "10+10") is not a question about the budget
        bool hasWords = IntentModel.Clean(forModel).Split(' ').Any(w => w.Length > 0 && w != "amt");
        if (!hasWords)
        {
            return new AskResult("That doesn't look like a question about your budget.\n\n" + HelpText, Labels["unknown"], 1f, false);
        }

        (string intent, float confidence) = _intent.Predict(forModel);
        string label = Labels.TryGetValue(intent, out var l) ? l : intent;

        if (confidence < MinConfidence || intent == "unknown")
        {
            return new AskResult("I'm not sure what you mean, and I only answer questions about your own budget.\n\n" + HelpText, label, confidence, false);
        }
        if (intent == "help")
        {
            return new AskResult(HelpText, label, confidence, true);
        }

        Ctx c = await LoadContextAsync(userId, ct);
        string text = intent switch
        {
            "allowance_left" => AllowanceLeft(c),
            "can_afford" => CanAfford(c, FindAmount(question)),
            "top_spending" => TopSpending(c),
            "category_spending" => await CategorySpendingAsync(c, userId, category, categoryNames, ct),
            "spent_so_far" => await SpentSoFarAsync(c, userId, ct),
            "goal_progress" => await GoalProgressAsync(userId, goals, goal, ct),
            "upcoming_needs" => await UpcomingNeedsAsync(userId, ct),
            "daily_limit" => DailyLimit(c),
            _ => HelpText
        };

        return new AskResult(text, label, confidence, true);
    }

    // ---------- Context ----------
    private class Ctx
    {
        public bool HasAllowance;
        public decimal Allowance, Savings, Spent, Spendable, Remaining, GoalSaved;
        public string PeriodWord = "this month";
        public int DaysLeft, DaysElapsed;
        public List<Expense> Expenses = new List<Expense>();
    }

    private async Task<Ctx> LoadContextAsync(string userId, CancellationToken ct)
    {
        DateTime today = DateTime.Today;
        UserProfile? profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        string frequency = AllowancePeriod.Normalize(profile?.AllowanceFrequency);
        DateTime start = AllowancePeriod.GetStart(frequency, profile?.ResetDay ?? 1, today);
        DateTime end = AllowancePeriod.GetNextReset(frequency, profile?.ResetDay ?? 1, today);

        Ctx c = new Ctx();
        c.PeriodWord = AllowancePeriod.PeriodWord(frequency);
        c.DaysLeft = Math.Max(1, (end.Date - today.Date).Days);
        c.DaysElapsed = Math.Max(1, (today.Date - start.Date).Days + 1);
        c.Expenses = await _db.Expenses.Where(e => e.UserId == userId && e.SpentOn >= start && e.SpentOn < end).ToListAsync(ct);
        c.Spent = c.Expenses.Sum(e => e.Amount);
        // Money put into goals (minus money taken back) this period is not spending money anymore
        c.GoalSaved = await _db.GoalEntries
            .Where(e => e.UserId == userId && e.CreatedAt >= start && e.CreatedAt < end)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0m;
        c.HasAllowance = profile != null && profile.MonthlyAllowance > 0;
        if (c.HasAllowance)
        {
            c.Allowance = profile!.MonthlyAllowance;
            c.Savings = profile.SavingsGoal;
            c.Spendable = c.Allowance - c.Savings;
            c.Remaining = c.Spendable - c.Spent - c.GoalSaved;
        }
        return c;
    }

    private const string NoAllowance = "You haven't set your allowance yet. Add it on your Profile page and I can answer this.";

    // ---------- Answers ----------
    private static string AllowanceLeft(Ctx c)
    {
        if (!c.HasAllowance) return NoAllowance;
        string saving = c.Savings > 0 ? $" after setting aside your {M(c.Savings)} savings goal" : "";
        if (c.Remaining < 0)
        {
            return $"You are over your budget {c.PeriodWord} by {M(-c.Remaining)}{saving}. You have spent {M(c.Spent)} of {M(c.Spendable)}.";
        }
        string goals = c.GoalSaved > 0 ? $" and put {M(c.GoalSaved)} into your goals" : "";
        return $"You have {M(c.Remaining)} left {c.PeriodWord}{saving}. You have spent {M(c.Spent)}{goals} out of {M(c.Spendable)}, and there are {c.DaysLeft} day(s) left, about {M(c.Remaining / c.DaysLeft)} a day.";
    }

    private static string CanAfford(Ctx c, decimal? amount)
    {
        if (amount == null || amount <= 0) return "Tell me the amount, for example: \"Can I still afford PHP 500 this week?\"";
        if (!c.HasAllowance) return NoAllowance;

        decimal a = amount.Value;
        if (a <= c.Remaining)
        {
            decimal after = c.Remaining - a;
            decimal perDay = after / c.DaysLeft;
            decimal avgSoFar = c.Spent / c.DaysElapsed;
            string verdict = perDay >= avgSoFar
                ? "Yes, you can afford it."
                : "Yes, but it will be tight.";
            return $"{verdict} You have {M(c.Remaining)} left {c.PeriodWord}. After {M(a)} you would have {M(after)}, about {M(perDay)} a day for the next {c.DaysLeft} day(s). You have been spending about {M(avgSoFar)} a day so far.";
        }

        decimal missing = a - c.Remaining;
        if (c.Remaining >= 0 && a <= c.Remaining + c.Savings)
        {
            return $"Not without touching your savings. You have {M(c.Remaining)} left {c.PeriodWord}, so {M(a)} is {M(missing)} more than that. It would use part of your {M(c.Savings)} savings goal.";
        }
        return $"Not this time. You have {M(Math.Max(0, c.Remaining))} left {c.PeriodWord}, which is {M(a - Math.Max(0, c.Remaining))} short of {M(a)}.";
    }

    private static string TopSpending(Ctx c)
    {
        if (c.Expenses.Count == 0) return $"You haven't logged any expenses {c.PeriodWord} yet.";
        var top = c.Expenses.GroupBy(e => e.Category)
            .Select(g => new { Name = g.Key, Total = g.Sum(e => e.Amount) })
            .OrderByDescending(g => g.Total).Take(3).ToList();
        var lines = top.Select(t => $"• {t.Name}: {M(t.Total)} ({(t.Total / c.Spent * 100).ToString("N0", CultureInfo.InvariantCulture)}%)");
        return $"Your biggest spending {c.PeriodWord} (total {M(c.Spent)}):\n" + string.Join("\n", lines);
    }

    private async Task<string> CategorySpendingAsync(Ctx c, string userId, string? category, List<string> names, CancellationToken ct)
    {
        if (category == null)
        {
            return "Which category? For example: \"How much did I spend on Food?\"\nYour categories: " + string.Join(", ", names) + ".";
        }

        decimal spent = c.Expenses.Where(e => string.Equals(e.Category, category, StringComparison.OrdinalIgnoreCase)).Sum(e => e.Amount);
        string text = $"You spent {M(spent)} on {category} {c.PeriodWord}.";

        // Category limits on the Budgets page are monthly
        var limit = await _db.CategoryBudgets.FirstOrDefaultAsync(b => b.UserId == userId && b.CategoryName == category && b.LimitAmount > 0, ct);
        if (limit != null)
        {
            DateTime monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            decimal month = await _db.Expenses
                .Where(e => e.UserId == userId && e.Category == category && e.SpentOn >= monthStart && e.SpentOn < monthStart.AddMonths(1))
                .SumAsync(e => e.Amount, ct);
            decimal pct = month / limit.LimitAmount * 100;
            text += $"\nYour monthly limit for {category} is {M(limit.LimitAmount)}. You have used {M(month)} this month ({pct.ToString("N0", CultureInfo.InvariantCulture)}%).";
        }
        return text;
    }

    private async Task<string> SpentSoFarAsync(Ctx c, string userId, CancellationToken ct)
    {
        DateTime today = DateTime.Today;
        decimal todayTotal = await _db.Expenses.Where(e => e.UserId == userId && e.SpentOn >= today && e.SpentOn < today.AddDays(1)).SumAsync(e => e.Amount, ct);
        decimal week = await _db.Expenses.Where(e => e.UserId == userId && e.SpentOn >= today.AddDays(-6) && e.SpentOn < today.AddDays(1)).SumAsync(e => e.Amount, ct);
        return $"Today: {M(todayTotal)}\nLast 7 days: {M(week)}\nSpent {c.PeriodWord}: {M(c.Spent)}";
    }

    private async Task<string> GoalProgressAsync(string userId, List<Goal> goals, Goal? asked, CancellationToken ct)
    {
        if (goals.Count == 0) return "You don't have any goals yet. Add one on the Goals page and I can tell you when you can buy it.";

        BudgetPlan plan = await _planner.BuildAsync(userId, ct);
        var shown = asked != null ? new List<Goal> { asked } : goals.Take(3).ToList();
        List<string> lines = new List<string>();

        foreach (Goal g in shown)
        {
            decimal monthly = plan.GoalAmount(g.Id);
            GoalProjection p = GoalPlanner.Project(g, monthly, DateTime.Today);
            decimal pct = g.Price > 0 ? g.SavedSoFar / g.Price * 100 : 0;
            string line = $"{g.Name}: saved {M(g.SavedSoFar)} of {M(g.Price)} ({pct.ToString("N0", CultureInfo.InvariantCulture)}%).";

            if (monthly <= 0)
            {
                line += " Your plan isn't setting money aside for it right now. Check your Smart budget.";
            }
            else
            {
                line += $" With {M(monthly)} a month, you can pay in cash by {p.CashDate:MMMM yyyy}";
                line += p.MonthsToDownPayment == 0
                    ? $", or start the installment now at {M(p.MonthlyPayment)} a month."
                    : $", or take it home by installment in {p.MonthsToDownPayment} month(s) ({M(p.MonthlyPayment)} a month after the down payment).";
            }
            lines.Add(line);
        }
        return string.Join("\n\n", lines);
    }

    private async Task<string> UpcomingNeedsAsync(string userId, CancellationToken ct)
    {
        var events = await _db.PlannedEvents.Where(e => e.UserId == userId).ToListAsync(ct);
        if (events.Count == 0) return "You haven't added yearly needs yet. Add them on the Smart budget page, like school supplies every August.";

        int thisMonth = DateTime.Today.Month;
        var next = events
            .Select(e => new { Event = e, In = (e.Month - thisMonth + 12) % 12 })
            .OrderBy(x => x.In).Take(3).ToList();

        var lines = next.Select(x =>
        {
            string when = x.In == 0 ? "this month" : $"in {CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(x.Event.Month)} ({x.In} month(s) away)";
            string save = x.In > 0 ? $", set aside about {M(Math.Ceiling(x.Event.EstimatedAmount / (x.In + 1) / 10) * 10)} a month" : "";
            return $"• {x.Event.Name}: {M(x.Event.EstimatedAmount)} {when}{save}";
        });
        return "Coming up:\n" + string.Join("\n", lines);
    }

    private static string DailyLimit(Ctx c)
    {
        if (!c.HasAllowance) return NoAllowance;
        if (c.Remaining <= 0) return $"You have already used up your budget {c.PeriodWord}, so there is nothing left to spend per day.";
        return $"You can spend about {M(c.Remaining / c.DaysLeft)} a day for the next {c.DaysLeft} day(s) to stay within your budget ({M(c.Remaining)} left {c.PeriodWord}).";
    }

    // ---------- Picking details out of the question ----------
    private static (string? Category, string? Text) FindCategory(string question, List<string> names)
    {
        var candidates = new List<(string Category, string Word)>();
        foreach (string n in names) candidates.Add((n, n));
        foreach (var pair in Aliases)
        {
            string? owned = names.FirstOrDefault(n => string.Equals(n, pair.Key, StringComparison.OrdinalIgnoreCase));
            if (owned == null) continue;
            foreach (string w in pair.Value) candidates.Add((owned, w));
        }

        foreach (var cand in candidates.OrderByDescending(x => x.Word.Length))
        {
            Match m = Regex.Match(question, @"(?<![\p{L}\p{N}])" + Regex.Escape(cand.Word) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase);
            if (m.Success) return (cand.Category, m.Value);
        }
        return (null, null);
    }

    private static (Goal? Goal, string? Text) FindGoal(string question, List<Goal> goals)
    {
        foreach (Goal g in goals.OrderByDescending(g => g.Name.Length))
        {
            Match m = Regex.Match(question, Regex.Escape(g.Name), RegexOptions.IgnoreCase);
            if (m.Success) return (g, m.Value);
        }
        return (null, null);
    }

    private static decimal? FindAmount(string question)
    {
        Match m = Regex.Match(question, @"(?:php|₱)?\s*(\d[\d,]*(?:\.\d+)?)\s*(k\b|thousand|libo)?", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        if (!decimal.TryParse(m.Groups[1].Value.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value)) return null;
        if (m.Groups[2].Success) value *= 1000;
        return value > 0 && value <= 100000000 ? value : null;
    }

    private static string ReplaceFirst(string text, string find, string replacement)
    {
        int i = text.IndexOf(find, StringComparison.OrdinalIgnoreCase);
        return i < 0 ? text : text[..i] + replacement + text[(i + find.Length)..];
    }

    private static string M(decimal amount)
    {
        return "PHP " + amount.ToString(Math.Abs(amount) % 1 == 0 ? "N0" : "N2", CultureInfo.InvariantCulture);
    }
}
