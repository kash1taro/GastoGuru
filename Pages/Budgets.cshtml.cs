using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using GastoGuru.Data;
using GastoGuru.Models;
using GastoGuru.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GastoGuru.Pages;

[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class BudgetsModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly CategoryService _categories;

    public BudgetsModel(AppDbContext db, CategoryService categories)
    {
        _db = db;
        _categories = categories;
    }

    public class BudgetRow
    {
        public int CategoryId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Color { get; set; } = "#9aa8ae";
        public decimal? Limit { get; set; }
        public decimal Spent { get; set; }
        public int Percent { get; set; }
    }

    [TempData]
    public string? SuccessMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public List<BudgetRow> Rows { get; set; } = new List<BudgetRow>();
    public List<Category> Categories { get; set; } = new List<Category>();
    public Dictionary<string, int> UsageByName { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    // Real percent (can be above 100) used for the bar color and the label.
    public Dictionary<int, int> PercentRaw { get; set; } = new Dictionary<int, int>();

    public string MonthText { get; set; } = string.Empty;
    public int LimitCount { get; set; }
    public int EditingCategoryId { get; set; }
    public decimal MonthlyBudget { get; set; }


    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }

    public void OnGet(int? editId)
    {
        EditingCategoryId = editId ?? 0;
        LoadPage(GetUserId());
    }

    // ---------- Limits ----------
    public IActionResult OnPostSave()
    {
        string userId = GetUserId();
        List<Category> categories = _categories.GetCategories(userId);

        var oldQuery = from b in _db.CategoryBudgets
                       where b.UserId == userId
                       select b;
        List<CategoryBudget> oldBudgets = oldQuery.ToList();

        // Step 1: read and check every box first. Nothing is saved if one is wrong.
        Dictionary<string, decimal> newLimits = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (Category category in categories)
        {
            string text = (Request.Form["limit_" + category.Id].ToString() ?? string.Empty).Trim();
            if (text == string.Empty)
            {
                continue;
            }

            decimal value;
            bool ok = decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
            if (!ok)
            {
                ErrorMessage = "The limit for " + category.Name + " is not a valid number.";
                return RedirectToPage();
            }
            if (value < 0 || value > 1000000)
            {
                ErrorMessage = "The limit for " + category.Name + " must be between 0 and 1,000,000.";
                return RedirectToPage();
            }
            if (value == 0)
            {
                continue;
            }

            newLimits[category.Name] = Math.Round(value, 2);
        }

        decimal monthlyBudget = GetMonthlyBudget(userId);
        decimal totalLimits = newLimits.Values.Sum();
        if (monthlyBudget > 0 && totalLimits > monthlyBudget)
        {
            ErrorMessage = "Your limits add up to PHP " + totalLimits.ToString("N0") + ", which is more than your monthly budget of PHP " + monthlyBudget.ToString("N0") + ". Lower some limits and save again.";
            return RedirectToPage();
        }

        // Step 2: update, add or remove rows.
        foreach (CategoryBudget old in oldBudgets)
        {
            if (newLimits.ContainsKey(old.CategoryName))
            {
                old.LimitAmount = newLimits[old.CategoryName];
                newLimits.Remove(old.CategoryName);
            }
            else
            {
                _db.CategoryBudgets.Remove(old);
            }
        }

        foreach (KeyValuePair<string, decimal> pair in newLimits)
        {
            CategoryBudget budget = new CategoryBudget();
            budget.UserId = userId;
            budget.CategoryName = pair.Key;
            budget.LimitAmount = pair.Value;
            _db.CategoryBudgets.Add(budget);
        }

        _db.SaveChanges();
        SuccessMessage = "Your limits were saved.";
        return RedirectToPage();
    }

    public IActionResult OnPostClear()
    {
        string userId = GetUserId();

        var query = from b in _db.CategoryBudgets
                    where b.UserId == userId
                    select b;
        _db.CategoryBudgets.RemoveRange(query.ToList());
        _db.SaveChanges();

        SuccessMessage = "All limits were removed.";
        return RedirectToPage();
    }

    // ---------- Categories ----------
    public IActionResult OnPostAddCategory(string? name, string? color)
    {
        string userId = GetUserId();
        _categories.EnsureDefaults(userId);

        string cleanName = (name ?? string.Empty).Trim();
        string error = ValidateCategoryName(cleanName, userId, 0);
        if (error != string.Empty)
        {
            ErrorMessage = error;
            return GoTo(string.Empty);
        }

        // Remove an old limit that still uses this name
        RemoveBudgetByName(userId, cleanName);

        Category category = new Category();
        category.UserId = userId;
        category.Name = cleanName;
        category.Color = CleanColor(color);
        category.IsDefault = false;
        _db.Categories.Add(category);
        _db.SaveChanges();

        SuccessMessage = "Category \"" + cleanName + "\" added.";
        return GoTo(string.Empty);
    }

    public IActionResult OnPostUpdateCategory(int id, string? name, string? color)
    {
        string userId = GetUserId();
        Category? category = FindMyCategory(id);
        if (category == null)
        {
            return NotFound();
        }

        bool isOthers = CategoryService.IsOthers(category.Name);
        string oldName = category.Name;
        string newName = oldName;

        if (!isOthers)
        {
            newName = (name ?? string.Empty).Trim();
            string error = ValidateCategoryName(newName, userId, category.Id);
            if (error != string.Empty)
            {
                ErrorMessage = error;
                return GoTo("editId=" + id);
            }
        }

        category.Color = CleanColor(color);

        if (newName != oldName)
        {
            RenameExpenses(userId, oldName, newName);
            RemoveBudgetByName(userId, newName);
            RenameBudget(userId, oldName, newName);
            category.Name = newName;
        }

        _db.SaveChanges();

        SuccessMessage = "Category updated.";
        return GoTo(string.Empty);
    }

    public IActionResult OnPostDeleteCategory(int id)
    {
        string userId = GetUserId();
        Category? category = FindMyCategory(id);
        if (category == null)
        {
            return NotFound();
        }

        if (CategoryService.IsOthers(category.Name))
        {
            ErrorMessage = "Others cannot be deleted. It keeps the expenses of deleted categories.";
            return GoTo(string.Empty);
        }

        _categories.EnsureOthers(userId);

        string deletedName = category.Name;
        int moved = RenameExpenses(userId, deletedName, "Others");
        RemoveBudgetByName(userId, deletedName);

        _db.Categories.Remove(category);
        _db.SaveChanges();

        SuccessMessage = "\"" + deletedName + "\" deleted. " + moved + " expense(s) moved to Others.";
        return GoTo(string.Empty);
    }

    // ---------- Helpers ----------
    private IActionResult GoTo(string query)
    {
        string url = Url.Page("/Budgets") ?? "/Budgets";
        if (query != string.Empty)
        {
            url = url + "?" + query;
        }
        return Redirect(url + "#manage");
    }

    private Category? FindMyCategory(int id)
    {
        string userId = GetUserId();

        var query = from c in _db.Categories
                    where c.Id == id && c.UserId == userId
                    select c;

        return query.FirstOrDefault();
    }

    private string ValidateCategoryName(string name, string userId, int ignoreId)
    {
        if (name.Length == 0)
        {
            return "Please enter a category name.";
        }
        if (name.Length > 50)
        {
            return "A category name must be 50 characters or less.";
        }

        var duplicateQuery = from c in _db.Categories
                             where c.UserId == userId && c.Name == name && c.Id != ignoreId
                             select c;
        if (duplicateQuery.Any())
        {
            return "You already have a category called \"" + name + "\".";
        }

        return string.Empty;
    }

    private string CleanColor(string? color)
    {
        if (color != null && Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$"))
        {
            return color;
        }
        return "#9aa8ae";
    }

    private int RenameExpenses(string userId, string oldName, string newName)
    {
        var query = from e in _db.Expenses
                    where e.UserId == userId && e.Category == oldName
                    select e;

        List<Expense> list = query.ToList();
        foreach (Expense item in list)
        {
            item.Category = newName;
        }
        return list.Count;
    }

    private void RenameBudget(string userId, string oldName, string newName)
    {
        var query = from b in _db.CategoryBudgets
                    where b.UserId == userId && b.CategoryName == oldName
                    select b;

        foreach (CategoryBudget budget in query.ToList())
        {
            budget.CategoryName = newName;
        }
    }

    private void RemoveBudgetByName(string userId, string name)
    {
        var query = from b in _db.CategoryBudgets
                    where b.UserId == userId && b.CategoryName == name
                    select b;

        _db.CategoryBudgets.RemoveRange(query.ToList());
    }

    private decimal GetMonthlyBudget(string userId)
    {
        UserProfile? profile = _db.UserProfiles.FirstOrDefault(p => p.UserId == userId);
        if (profile == null || profile.MonthlyAllowance <= 0) return 0;
        string f = AllowancePeriod.Normalize(profile.AllowanceFrequency);
        return Math.Max(0, AllowancePeriod.ToMonthly(profile.MonthlyAllowance, f) - AllowancePeriod.ToMonthly(profile.SavingsGoal, f));
    }

    private void LoadPage(string userId)
    {
        MonthlyBudget = GetMonthlyBudget(userId);
        DateTime today = DateTime.Today;
        DateTime monthStart = new DateTime(today.Year, today.Month, 1);
        DateTime nextMonth = monthStart.AddMonths(1);
        MonthText = monthStart.ToString("MMMM yyyy");

        Categories = _categories.GetCategories(userId);

        var budgetQuery = from b in _db.CategoryBudgets
                          where b.UserId == userId
                          select b;
        Dictionary<string, decimal> limits = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (CategoryBudget budget in budgetQuery.ToList())
        {
            limits[budget.CategoryName] = budget.LimitAmount;
        }

        var expenseQuery = from e in _db.Expenses
                           where e.UserId == userId
                           select e;
        Dictionary<string, decimal> spent = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (Expense expense in expenseQuery.ToList())
        {
            if (UsageByName.ContainsKey(expense.Category))
            {
                UsageByName[expense.Category] = UsageByName[expense.Category] + 1;
            }
            else
            {
                UsageByName[expense.Category] = 1;
            }

            if (expense.SpentOn >= monthStart && expense.SpentOn < nextMonth)
            {
                if (spent.ContainsKey(expense.Category))
                {
                    spent[expense.Category] = spent[expense.Category] + expense.Amount;
                }
                else
                {
                    spent[expense.Category] = expense.Amount;
                }
            }
        }

        foreach (Category category in Categories)
        {
            BudgetRow item = new BudgetRow();
            item.CategoryId = category.Id;
            item.Name = category.Name;
            item.Color = category.Color;

            if (spent.ContainsKey(category.Name))
            {
                item.Spent = spent[category.Name];
            }

            if (limits.ContainsKey(category.Name))
            {
                item.Limit = limits[category.Name];
                LimitCount++;
                if (item.Limit.Value > 0)
                {
                    decimal percent = item.Spent / item.Limit.Value * 100;
                    item.Percent = (int)Math.Min(percent, 100);
                    PercentRaw[category.Id] = (int)Math.Min(percent, 999);
                }
            }

            Rows.Add(item);
        }
    }
}

