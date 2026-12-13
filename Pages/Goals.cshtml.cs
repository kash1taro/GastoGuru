using System.Security.Claims;
using GastoGuru.Data;
using GastoGuru.Models;
using GastoGuru.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GastoGuru.Pages;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class GoalsModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly BudgetPlannerService _planner;

    public GoalsModel(AppDbContext db, BudgetPlannerService planner)
    {
        _db = db;
        _planner = planner;
    }

    public class GoalView
    {
        public Goal Goal { get; set; } = new Goal();
        public decimal Monthly { get; set; }
        public GoalProjection Projection { get; set; } = new GoalProjection();
        public List<GoalEntry> History { get; set; } = new List<GoalEntry>();
    }

    [TempData] public string? SuccessMessage { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    public List<GoalView> Items { get; set; } = new List<GoalView>();
    public decimal MonthlyIncome { get; set; }
    public decimal Shortfall { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        string userId = GetUserId();
        BudgetPlan plan = await _planner.BuildAsync(userId, ct);
        MonthlyIncome = plan.MonthlyIncome;
        Shortfall = plan.Shortfall;

        var goals = await _db.Goals.Where(g => g.UserId == userId).OrderBy(g => g.Priority).ThenBy(g => g.Id).ToListAsync(ct);
        var entries = await _db.GoalEntries.Where(e => e.UserId == userId).OrderByDescending(e => e.Id).ToListAsync(ct);

        foreach (Goal g in goals)
        {
            decimal monthly = plan.GoalAmount(g.Id);
            Items.Add(new GoalView
            {
                Goal = g,
                Monthly = monthly,
                Projection = GoalPlanner.Project(g, monthly, DateTime.Today),
                History = entries.Where(e => e.GoalId == g.Id).Take(5).ToList()
            });
        }
    }

    public IActionResult OnPostAdd(string? name, decimal? price, string? paymentType, decimal? downPayment, int? months, decimal? rate, int? priority, DateTime? targetDate)
    {
        string clean = (name ?? string.Empty).Trim();
        if (clean.Length == 0 || clean.Length > 60 || price == null || price <= 0 || price > 100000000)
        {
            ErrorMessage = "Enter a goal name (up to 60 characters) and a price greater than 0.";
            return RedirectToPage();
        }
        if (paymentType == "Installment")
        {
            if (downPayment < 0 || downPayment > price)
            {
                ErrorMessage = "The down payment must be between PHP 0 and the price.";
                return RedirectToPage();
            }
            if (months != null && (months < 1 || months > 60))
            {
                ErrorMessage = "Months to pay must be between 1 and 60.";
                return RedirectToPage();
            }
            if (rate != null && (rate < 0 || rate > 100))
            {
                ErrorMessage = "The interest must be between 0% and 100%.";
                return RedirectToPage();
            }
        }

        if (targetDate.HasValue && targetDate.Value.Date < DateTime.Today)
        {
            ErrorMessage = "Choose a goal date that is today or later.";
            return RedirectToPage();
        }

        _db.Goals.Add(new Goal
        {
            UserId = GetUserId(),
            Name = clean,
            Price = Math.Round(price.Value, 2),
            PaymentType = paymentType == "Installment" ? "Installment" : "Cash",
            DownPayment = paymentType == "Installment" ? Math.Round(downPayment ?? 0, 2) : 0,
            InstallmentMonths = paymentType == "Installment" ? (months ?? 12) : 12,
            InterestRatePerYear = paymentType == "Installment" ? Math.Round(rate ?? 0, 2) : 0,
            Priority = Math.Clamp(priority ?? 2, 1, 3),
            TargetDate = targetDate?.Date
        });
        _db.SaveChanges();
        SuccessMessage = "Goal \"" + clean + "\" added.";
        return RedirectToPage();
    }

    // Money set aside for the goal
    public IActionResult OnPostDeposit(int id, decimal? amount)
    {
        Goal? goal = FindMyGoal(id);
        if (goal == null) return NotFound();

        if (amount == null || amount <= 0 || amount > 100000000)
        {
            ErrorMessage = "Enter an amount greater than 0.";
            return RedirectToPage();
        }

        decimal value = Math.Round(amount.Value, 2);

        // No point saving more than the goal costs
        decimal room = goal.Price - goal.SavedSoFar;
        if (room <= 0)
        {
            ErrorMessage = goal.Name + " is already fully saved.";
            return RedirectToPage();
        }
        if (value > room)
        {
            ErrorMessage = "You only need PHP " + room.ToString("N0") + " more for " + goal.Name + ".";
            return RedirectToPage();
        }

        // Do not move more money into goals than is left to spend this period
        string userId = GetUserId();
        UserProfile? profile = _db.UserProfiles.FirstOrDefault(p => p.UserId == userId);
        if (profile != null && profile.MonthlyAllowance > 0)
        {
            string frequency = AllowancePeriod.Normalize(profile.AllowanceFrequency);
            DateTime start = AllowancePeriod.GetStart(frequency, profile.ResetDay, DateTime.Today);
            DateTime end = AllowancePeriod.GetNextReset(frequency, profile.ResetDay, DateTime.Today);
            decimal spent = _db.Expenses.Where(e => e.UserId == userId && e.SpentOn >= start && e.SpentOn < end).Sum(e => (decimal?)e.Amount) ?? 0m;
            decimal moved = _db.GoalEntries.Where(e => e.UserId == userId && e.CreatedAt >= start && e.CreatedAt < end).Sum(e => (decimal?)e.Amount) ?? 0m;
            decimal left = Math.Max(0, profile.MonthlyAllowance - profile.SavingsGoal - spent - moved);
            if (value > left)
            {
                ErrorMessage = "You only have PHP " + left.ToString("N0") + " left " + AllowancePeriod.PeriodWord(frequency) + ", so adding PHP " + value.ToString("N0") + " would put you over budget.";
                return RedirectToPage();
            }
        }

        goal.SavedSoFar += value;
        _db.GoalEntries.Add(new GoalEntry { GoalId = goal.Id, UserId = userId, Amount = value });
        _db.SaveChanges();

        SuccessMessage = "Added PHP " + value.ToString("N0") + " to " + goal.Name + ".";
        return RedirectToPage();
    }

    public IActionResult OnPostTargetDate(int id, DateTime? targetDate)
    {
        Goal? goal = FindMyGoal(id);
        if (goal == null) return NotFound();

        if (targetDate.HasValue && targetDate.Value.Date < DateTime.Today)
        {
            ErrorMessage = "Choose a goal date that is today or later.";
            return RedirectToPage();
        }

        goal.TargetDate = targetDate?.Date;
        _db.SaveChanges();
        SuccessMessage = targetDate.HasValue
            ? "Target date updated for " + goal.Name + "."
            : "Target date cleared for " + goal.Name + ".";
        return RedirectToPage();
    }

    // Money taken out of the goal, for example in an emergency
    public IActionResult OnPostWithdraw(int id, decimal? amount, string? reason)
    {
        Goal? goal = FindMyGoal(id);
        if (goal == null) return NotFound();

        if (amount == null || amount <= 0 || amount > 100000000)
        {
            ErrorMessage = "Enter an amount greater than 0 to withdraw.";
            return RedirectToPage();
        }

        decimal value = Math.Round(amount.Value, 2);
        if (value > goal.SavedSoFar)
        {
            ErrorMessage = "You only have PHP " + goal.SavedSoFar.ToString("N0") + " saved for " + goal.Name + ".";
            return RedirectToPage();
        }

        string note = (reason ?? string.Empty).Trim();
        if (note.Length > 60)
        {
            ErrorMessage = "The reason must be 60 characters or less.";
            return RedirectToPage();
        }

        goal.SavedSoFar -= value;
        _db.GoalEntries.Add(new GoalEntry { GoalId = goal.Id, UserId = GetUserId(), Amount = -value, Note = note.Length == 0 ? null : note });
        _db.SaveChanges();

        SuccessMessage = "Took PHP " + value.ToString("N0") + " out of " + goal.Name + ". Your date was updated.";
        return RedirectToPage();
    }

    // Removes the newest entry, as if it never happened (for typing the wrong amount)
    public IActionResult OnPostUndo(int id)
    {
        Goal? goal = FindMyGoal(id);
        if (goal == null) return NotFound();

        string userId = GetUserId();
        GoalEntry? last = _db.GoalEntries
            .Where(e => e.GoalId == goal.Id && e.UserId == userId)
            .OrderByDescending(e => e.Id)
            .FirstOrDefault();

        if (last == null)
        {
            ErrorMessage = "There is nothing to undo.";
            return RedirectToPage();
        }

        goal.SavedSoFar = Math.Max(0, goal.SavedSoFar - last.Amount);
        _db.GoalEntries.Remove(last);
        _db.SaveChanges();

        SuccessMessage = "Undid " + (last.Amount >= 0 ? "+" : "-") + "PHP " + Math.Abs(last.Amount).ToString("N0") + " for " + goal.Name + ".";
        return RedirectToPage();
    }

    public IActionResult OnPostSwitch(int id)
    {
        Goal? goal = FindMyGoal(id);
        if (goal == null) return NotFound();
        goal.PaymentType = goal.PaymentType == "Installment" ? "Cash" : "Installment";
        _db.SaveChanges();
        return RedirectToPage();
    }

    public IActionResult OnPostDelete(int id)
    {
        Goal? goal = FindMyGoal(id);
        if (goal == null) return NotFound();
        _db.Goals.Remove(goal);
        _db.SaveChanges();
        SuccessMessage = "Goal deleted.";
        return RedirectToPage();
    }

    private Goal? FindMyGoal(int id)
    {
        string userId = GetUserId();
        return _db.Goals.FirstOrDefault(g => g.Id == id && g.UserId == userId);
    }

    private string GetUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
}
