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
public class ProfileModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly CategoryService _categories;

    public ProfileModel(AppDbContext db, CategoryService categories)
    {
        _db = db;
        _categories = categories;
    }

    [TempData]
    public string? SuccessMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    // Account
    public bool IsGuest { get; set; }
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int ExpenseCount { get; set; }
    public bool EditingProfile { get; set; }
    public int? EditingCategoryId { get; set; }

    // Categories
    public List<Category> Categories { get; set; } = new List<Category>();
    public Dictionary<string, int> UsageByName { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    // Allowance
    public decimal Allowance { get; set; }
    public decimal SavingsGoal { get; set; }
    public string Frequency { get; set; } = "Monthly";
    public int ResetDay { get; set; } = 1;
    public int ResetDayOfMonth { get; set; } = 1;
    public int ResetDayOfWeek { get; set; } = 1;
    public DateTime PeriodStart { get; set; }
    public DateTime NextReset { get; set; }
    public decimal Spent { get; set; }
    public decimal Remaining { get; set; }
    public decimal GoalSaved { get; set; }

    public void OnGet(string? edit, int? categoryId)
    {
        EditingProfile = edit == "profile";
        EditingCategoryId = categoryId;
        LoadPage();
    }

    // ---------- Profile information ----------
    public IActionResult OnPostSaveProfile(string? fullName)
    {
        string name = (fullName ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            ErrorMessage = "Please enter your name.";
            return GoTo("edit=profile", "profile");
        }
        if (name.Length > 60)
        {
            ErrorMessage = "Your name must be 60 characters or less.";
            return GoTo("edit=profile", "profile");
        }

        UserProfile profile = GetOrCreateProfile();
        profile.DisplayName = name;
        _db.SaveChanges();

        SuccessMessage = "Profile updated.";
        return GoTo("", "profile");
    }

    // ---------- Allowance ----------
    public IActionResult OnPostSaveAllowance(decimal? amount, decimal? savings, string? frequency, int? dayOfMonth, int? dayOfWeek)
    {
        if (amount == null || amount < 0 || amount > 1000000)
        {
            ErrorMessage = "Enter a valid allowance amount between 0 and 1,000,000.";
            return GoTo("", "allowance");
        }

        decimal amountValue = Math.Round(amount.Value, 2);
        decimal savingsValue = Math.Round(savings ?? 0, 2);

        if (savingsValue < 0)
        {
            ErrorMessage = "Your savings goal cannot be negative.";
            return GoTo("", "allowance");
        }
        if (savingsValue > amountValue)
        {
            ErrorMessage = "Your savings goal cannot be more than your allowance.";
            return GoTo("", "allowance");
        }

        if (frequency != "Daily" && frequency != "Weekly" && frequency != AllowancePeriod.SemiMonth && frequency != "Monthly")
        {
            ErrorMessage = "Choose Daily, Weekly or Monthly.";
            return GoTo("", "allowance");
        }

        int resetDay = 1;
        if (frequency == "Monthly")
        {
            int monthDay = dayOfMonth ?? 1;
            if (monthDay < 1 || monthDay > 28)
            {
                ErrorMessage = "The reset day of the month must be between 1 and 28.";
                return GoTo("", "allowance");
            }
            resetDay = monthDay;
        }
        if (frequency == "Weekly")
        {
            int weekDay = dayOfWeek ?? 1;
            if (weekDay < 0 || weekDay > 6)
            {
                ErrorMessage = "Choose a valid day of the week.";
                return GoTo("", "allowance");
            }
            resetDay = weekDay;
        }

        UserProfile profile = GetOrCreateProfile();
        profile.MonthlyAllowance = amountValue;
        profile.SavingsGoal = savingsValue;
        profile.AllowanceFrequency = frequency;
        profile.ResetDay = resetDay;
        _db.SaveChanges();

        SuccessMessage = "Allowance updated. Your expense history was not changed.";
        return GoTo("", "allowance");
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
            return GoTo("", "categories");
        }

        Category category = new Category();
        category.UserId = userId;
        category.Name = cleanName;
        category.Color = CleanColor(color);
        category.IsDefault = false;
        _db.Categories.Add(category);
        _db.SaveChanges();

        SuccessMessage = "Category \"" + cleanName + "\" added.";
        return GoTo("", "categories");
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
                return GoTo("categoryId=" + id, "categories");
            }
        }

        category.Color = CleanColor(color);

        if (newName != oldName)
        {
            RenameExpenses(userId, oldName, newName);
            category.Name = newName;
        }

        _db.SaveChanges();

        SuccessMessage = "Category updated.";
        return GoTo("", "categories");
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
            ErrorMessage = "The Others category cannot be deleted. It keeps the expenses of deleted categories.";
            return GoTo("", "categories");
        }

        _categories.EnsureOthers(userId);

        string deletedName = category.Name;
        int moved = RenameExpenses(userId, deletedName, "Others");

        _db.Categories.Remove(category);
        _db.SaveChanges();

        SuccessMessage = "Category \"" + deletedName + "\" deleted. " + moved + " expense(s) moved to Others.";
        return GoTo("", "categories");
    }

    // ---------- Helpers ----------
    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }

    private IActionResult GoTo(string query, string fragment)
    {
        string url = Url.Page("/Profile") ?? "/Profile";
        if (query != string.Empty)
        {
            url = url + "?" + query;
        }
        return Redirect(url + "#" + fragment);
    }

    private UserProfile? FindMyProfile()
    {
        string userId = GetUserId();

        var query = from p in _db.UserProfiles
                    where p.UserId == userId
                    select p;

        return query.FirstOrDefault();
    }

    private UserProfile GetOrCreateProfile()
    {
        UserProfile? profile = FindMyProfile();
        if (profile == null)
        {
            profile = new UserProfile();
            profile.UserId = GetUserId();
            profile.AllowanceFrequency = "Monthly";
            profile.ResetDay = 1;
            _db.UserProfiles.Add(profile);
        }
        return profile;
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

    private void LoadPage()
    {
        string userId = GetUserId();
        string accountName = User.Identity?.Name ?? string.Empty;

        IsGuest = !accountName.Contains("@");
        Email = IsGuest ? "Guest account (no email)" : accountName;

        UserProfile? profile = FindMyProfile();
        if (profile != null)
        {
            DisplayName = profile.DisplayName;
            Allowance = profile.MonthlyAllowance;
            SavingsGoal = profile.SavingsGoal;
            Frequency = AllowancePeriod.Normalize(profile.AllowanceFrequency);
            ResetDay = profile.ResetDay;
        }

        if (Frequency == "Weekly" && ResetDay >= 0 && ResetDay <= 6)
        {
            ResetDayOfWeek = ResetDay;
        }
        if (Frequency == "Monthly" && ResetDay >= 1 && ResetDay <= 28)
        {
            ResetDayOfMonth = ResetDay;
        }

        // Categories and how many expenses use each one
        Categories = _categories.GetCategories(userId);

        var usageQuery = from e in _db.Expenses
                         where e.UserId == userId
                         group e by e.Category into g
                         select new { Name = g.Key, Total = g.Count() };
        foreach (var row in usageQuery.ToList())
        {
            UsageByName[row.Name] = row.Total;
            ExpenseCount = ExpenseCount + row.Total;
        }

        // Allowance for the current period
        DateTime today = DateTime.Today;
        PeriodStart = AllowancePeriod.GetStart(Frequency, ResetDay, today);
        NextReset = AllowancePeriod.GetNextReset(Frequency, ResetDay, today);

        var spentQuery = from e in _db.Expenses
                         where e.UserId == userId && e.SpentOn >= PeriodStart && e.SpentOn < NextReset
                         select e.Amount;
        List<decimal> amounts = spentQuery.ToList();
        Spent = amounts.Sum();
        GoalSaved = _db.GoalEntries
            .Where(e => e.UserId == userId && e.CreatedAt >= PeriodStart && e.CreatedAt < NextReset)
            .Sum(e => (decimal?)e.Amount) ?? 0m;
        Remaining = Allowance - SavingsGoal - Spent - GoalSaved;
    }
}
