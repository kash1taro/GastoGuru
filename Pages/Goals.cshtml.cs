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
        foreach (Goal g in goals)
        {
            decimal monthly = plan.GoalAmount(g.Id);
            Items.Add(new GoalView { Goal = g, Monthly = monthly, Projection = GoalPlanner.Project(g, monthly, DateTime.Today) });
        }
    }

    public IActionResult OnPostAdd(string? name, decimal? price, string? paymentType, decimal? downPayment, int? months, decimal? rate, int? priority)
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

        _db.Goals.Add(new Goal
        {
            UserId = GetUserId(),
            Name = clean,
            Price = Math.Round(price.Value, 2),
            PaymentType = paymentType == "Installment" ? "Installment" : "Cash",
            DownPayment = paymentType == "Installment" ? Math.Round(downPayment ?? 0, 2) : 0,
            InstallmentMonths = paymentType == "Installment" ? (months ?? 12) : 12,
            InterestRatePerYear = paymentType == "Installment" ? Math.Round(rate ?? 0, 2) : 0,
            Priority = Math.Clamp(priority ?? 2, 1, 3)
        });
        _db.SaveChanges();
        SuccessMessage = "Goal \"" + clean + "\" added.";
        return RedirectToPage();
    }

    public IActionResult OnPostSave(int id, decimal? amount)
    {
        Goal? goal = FindMyGoal(id);
        if (goal == null) return NotFound();
        if (amount == null || amount == 0 || Math.Abs(amount.Value) > 100000000)
        {
            ErrorMessage = "Enter an amount to add (use a negative number to take money out).";
            return RedirectToPage();
        }
        goal.SavedSoFar = Math.Max(0, goal.SavedSoFar + Math.Round(amount.Value, 2));
        _db.SaveChanges();
        SuccessMessage = "Saved amount for " + goal.Name + " updated.";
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