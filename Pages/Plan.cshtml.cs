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
public class PlanModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly BudgetPlannerService _planner;
    private readonly CategoryService _categories;
    private readonly ExpenseCategoryModel _model;

    public PlanModel(AppDbContext db, BudgetPlannerService planner, CategoryService categories, ExpenseCategoryModel model)
    {
        _db = db;
        _planner = planner;
        _categories = categories;
        _model = model;
    }

    [TempData] public string? SuccessMessage { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    public BudgetPlan Plan { get; set; } = new BudgetPlan();
    public List<PlannedEvent> Events { get; set; } = new List<PlannedEvent>();
    public List<string> CategoryNames { get; set; } = new List<string>();
    public bool Welcome { get; set; }

    public double ModelAccuracy => _model.Accuracy;
    public int ModelRows => _model.TrainingRows;

    public async Task OnGetAsync(int? welcome, CancellationToken ct)
    {
        string userId = GetUserId();
        Welcome = welcome == 1;
        Plan = await _planner.BuildAsync(userId, ct);
        Events = await _db.PlannedEvents.Where(e => e.UserId == userId).OrderBy(e => e.Month).ToListAsync(ct);
        CategoryNames = _categories.GetNames(userId);
    }

    // Saves the plan's category amounts as the monthly limits on the Budgets page
    public async Task<IActionResult> OnPostApplyAsync(CancellationToken ct)
    {
        string userId = GetUserId();
        BudgetPlan plan = await _planner.BuildAsync(userId, ct);
        if (plan.Shortfall > 0)
        {
            ErrorMessage = "Your needs are PHP " + plan.Shortfall.ToString("N0") + " more than your income, so this plan can't be used as limits yet. Lower Food or Transport first.";
            return RedirectToPage();
        }
        Dictionary<string, decimal> limits = BudgetPlannerService.ToCategoryLimits(plan);
        if (limits.Count == 0)
        {
            ErrorMessage = "There is nothing to apply yet. Set your income first.";
            return RedirectToPage();
        }

        var old = _db.CategoryBudgets.Where(b => b.UserId == userId).ToList();
        _db.CategoryBudgets.RemoveRange(old);
        foreach (var pair in limits)
        {
            _db.CategoryBudgets.Add(new CategoryBudget { UserId = userId, CategoryName = pair.Key, LimitAmount = pair.Value });
        }
        await _db.SaveChangesAsync(ct);

        SuccessMessage = "Your monthly limits now follow this plan. You can still edit them on the Budgets page.";
        return RedirectToPage();
    }

    public IActionResult OnPostAddEvent(string? name, string? category, int month, decimal? amount)
    {
        string userId = GetUserId();
        string clean = (name ?? string.Empty).Trim();
        if (clean.Length == 0 || clean.Length > 60 || month < 1 || month > 12 || amount == null || amount <= 0 || amount > 10000000)
        {
            ErrorMessage = "Enter a name, a month and an amount greater than 0.";
            return RedirectToPage();
        }
        List<string> names = _categories.GetNames(userId);
        string cat = names.FirstOrDefault(n => string.Equals(n, category, StringComparison.OrdinalIgnoreCase)) ?? "Others";

        _db.PlannedEvents.Add(new PlannedEvent { UserId = userId, Name = clean, CategoryName = cat, Month = month, EstimatedAmount = Math.Round(amount.Value, 2) });
        _db.SaveChanges();
        SuccessMessage = "Planned need added.";
        return RedirectToPage();
    }

    public IActionResult OnPostDeleteEvent(int id)
    {
        string userId = GetUserId();
        PlannedEvent? ev = _db.PlannedEvents.FirstOrDefault(e => e.Id == id && e.UserId == userId);
        if (ev == null) return NotFound();
        _db.PlannedEvents.Remove(ev);
        _db.SaveChanges();
        SuccessMessage = "Planned need removed.";
        return RedirectToPage();
    }

    private string GetUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
}
