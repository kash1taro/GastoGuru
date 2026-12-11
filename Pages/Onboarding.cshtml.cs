using System.Security.Claims;
using GastoGuru.Data;
using GastoGuru.Models;
using GastoGuru.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GastoGuru.Pages;

[Authorize]
public class OnboardingModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly CategoryService _categories;

    public OnboardingModel(AppDbContext db, CategoryService categories)
    {
        _db = db;
        _categories = categories;
    }

    public class GoalInput
    {
        public string? Name { get; set; }
        public decimal? Price { get; set; }
        public string PaymentType { get; set; } = "Cash";
        public decimal? DownPayment { get; set; }
        public int? Months { get; set; }
        public decimal? Rate { get; set; }
    }

    public class NeedInput
    {
        public bool Include { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int Month { get; set; } = 8;
        public decimal? Amount { get; set; }
    }

    [BindProperty] public string? DisplayName { get; set; }
    [BindProperty] public string IncomeType { get; set; } = "Allowance";
    [BindProperty] public decimal? Amount { get; set; }
    [BindProperty] public string Frequency { get; set; } = "Monthly";
    [BindProperty] public int DayOfMonth { get; set; } = 1;
    [BindProperty] public int DayOfWeek { get; set; } = 1;
    [BindProperty] public decimal? Savings { get; set; }
    [BindProperty] public List<GoalInput> Goals { get; set; } = new List<GoalInput>();
    [BindProperty] public List<NeedInput> Needs { get; set; } = new List<NeedInput>();

    public List<string> CategoryNames { get; set; } = new List<string>();
    public string? Error { get; set; }
    public int ErrorStep { get; set; }   // which step to open again when there is an error

    public void OnGet()
    {
        string userId = GetUserId();
        UserProfile? profile = _db.UserProfiles.FirstOrDefault(p => p.UserId == userId);
        if (profile != null)
        {
            DisplayName = profile.DisplayName;
            IncomeType = profile.IncomeType;
            Amount = profile.MonthlyAllowance > 0 ? profile.MonthlyAllowance : null;
            Frequency = AllowancePeriod.Normalize(profile.AllowanceFrequency);
            Savings = profile.SavingsGoal > 0 ? profile.SavingsGoal : null;
        }

        Goals = new List<GoalInput> { new GoalInput(), new GoalInput(), new GoalInput() };
        Needs = new List<NeedInput>
        {
            new NeedInput { Include = true, Name = "School supplies (start of school year)", Category = "School Supplies", Month = 8, Amount = 1500 },
            new NeedInput { Include = false, Name = "Enrollment and misc. fees", Category = "Bills", Month = 8, Amount = 3000 },
            new NeedInput { Include = false, Name = "2nd semester supplies", Category = "School Supplies", Month = 1, Amount = 800 },
            new NeedInput { Include = false, Name = "Christmas gifts", Category = "Others", Month = 12, Amount = 1000 },
            new NeedInput { Include = false, Name = "Birthday celebration", Category = "Entertainment", Month = DateTime.Today.Month, Amount = 500 },
        };
        CategoryNames = _categories.GetNames(userId);
    }

    public IActionResult OnPost()
    {
        string userId = GetUserId();
        CategoryNames = _categories.GetNames(userId);

        // ---------- Check everything before saving anything ----------
        if (Amount == null || Amount <= 0 || Amount > 1000000)
        {
            return Fail("Enter how much you receive, between PHP 1 and PHP 1,000,000.", 0);
        }
        string frequency = AllowancePeriod.Normalize(Frequency);

        decimal savings = Math.Round(Savings ?? 0, 2);
        if (savings < 0 || savings > Amount)
        {
            return Fail("Your savings must be between PHP 0 and the amount you receive.", 1);
        }
        if ((DisplayName ?? string.Empty).Trim().Length > 60)
        {
            return Fail("Your name must be 60 characters or less.", 1);
        }

        for (int i = 0; i < Goals.Count; i++)
        {
            GoalInput g = Goals[i];
            string name = (g.Name ?? string.Empty).Trim();
            if (name.Length == 0 && g.Price == null)
            {
                continue; // empty row, skipped on purpose
            }

            string label = name.Length > 0 ? name : "goal " + (i + 1);
            if (name.Length == 0)
            {
                return Fail("Enter a name for goal " + (i + 1) + ", or clear its price.", 2);
            }
            if (name.Length > 60)
            {
                return Fail("The name of " + label + " must be 60 characters or less.", 2);
            }
            if (g.Price == null || g.Price <= 0 || g.Price > 100000000)
            {
                return Fail("Enter a price above PHP 0 for " + label + ".", 2);
            }
            if (g.PaymentType == "Installment")
            {
                if (g.DownPayment < 0 || g.DownPayment > g.Price)
                {
                    return Fail("The down payment for " + label + " must be between PHP 0 and its price.", 2);
                }
                if (g.Months != null && (g.Months < 1 || g.Months > 60))
                {
                    return Fail("Months to pay for " + label + " must be between 1 and 60.", 2);
                }
                if (g.Rate != null && (g.Rate < 0 || g.Rate > 100))
                {
                    return Fail("The interest for " + label + " must be between 0% and 100%.", 2);
                }
            }
        }

        foreach (NeedInput n in Needs.Where(n => n.Include))
        {
            if (n.Amount == null || n.Amount <= 0 || n.Amount > 10000000)
            {
                return Fail("Enter an amount above PHP 0 for " + n.Name + ", or uncheck it.", 3);
            }
            if (n.Month < 1 || n.Month > 12)
            {
                return Fail("Choose a month for " + n.Name + ".", 3);
            }
        }

        // ---------- Save ----------
        UserProfile? profile = _db.UserProfiles.FirstOrDefault(p => p.UserId == userId);
        if (profile == null)
        {
            profile = new UserProfile { UserId = userId };
            _db.UserProfiles.Add(profile);
        }

        profile.DisplayName = (DisplayName ?? string.Empty).Trim();
        profile.IncomeType = IncomeType == "Salary" ? "Salary" : "Allowance";
        profile.MonthlyAllowance = Math.Round(Amount.Value, 2);
        profile.SavingsGoal = savings;
        profile.AllowanceFrequency = frequency;
        profile.ResetDay = frequency == "Weekly" ? Math.Clamp(DayOfWeek, 0, 6) : Math.Clamp(DayOfMonth, 1, 28);
        profile.OnboardingDone = true;

        foreach (GoalInput g in Goals)
        {
            string name = (g.Name ?? string.Empty).Trim();
            if (name.Length == 0 || g.Price == null) continue;

            Goal goal = new Goal
            {
                UserId = userId,
                Name = name,
                Price = Math.Round(g.Price.Value, 2),
                PaymentType = g.PaymentType == "Installment" ? "Installment" : "Cash",
                DownPayment = g.PaymentType == "Installment" ? Math.Round(g.DownPayment ?? 0, 2) : 0,
                InstallmentMonths = g.PaymentType == "Installment" ? (g.Months ?? 12) : 12,
                InterestRatePerYear = g.PaymentType == "Installment" ? Math.Round(g.Rate ?? 0, 2) : 0,
            };
            _db.Goals.Add(goal);
        }

        foreach (NeedInput n in Needs.Where(n => n.Include))
        {
            string category = CategoryNames.FirstOrDefault(c => string.Equals(c, n.Category, StringComparison.OrdinalIgnoreCase)) ?? "Others";
            _db.PlannedEvents.Add(new PlannedEvent
            {
                UserId = userId,
                Name = n.Name.Length > 60 ? n.Name[..60] : n.Name,
                CategoryName = category,
                Month = n.Month,
                EstimatedAmount = Math.Round(n.Amount!.Value, 2)
            });
        }

        _db.SaveChanges();
        return RedirectToPage("/Plan", new { welcome = 1 });
    }

    public IActionResult OnPostSkip()
    {
        string userId = GetUserId();
        UserProfile? profile = _db.UserProfiles.FirstOrDefault(p => p.UserId == userId);
        if (profile == null)
        {
            profile = new UserProfile { UserId = userId };
            _db.UserProfiles.Add(profile);
        }
        profile.OnboardingDone = true;
        _db.SaveChanges();
        return RedirectToPage("/Index");
    }

    private IActionResult Fail(string message, int step)
    {
        Error = message;
        ErrorStep = step;
        while (Goals.Count < 3) Goals.Add(new GoalInput());
        return Page();
    }

    private string GetUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
}