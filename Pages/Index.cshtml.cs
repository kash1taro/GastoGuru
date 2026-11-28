using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using GastoGuru.Data;
using GastoGuru.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using GastoGuru.Services;

namespace GastoGuru.Pages;

public class IndexModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly ICategorizationService _categorizer;
    private readonly CategoryService _categories;

    public IndexModel(AppDbContext db, ICategorizationService categorizer, CategoryService categories)
    {
        _db = db;
        _categorizer = categorizer;
        _categories = categories;
    }

    public List<Expense> ExpenseList { get; set; } = new List<Expense>();

    public Dictionary<string, string> CategoryColors { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public decimal TotalSpent { get; set; }

    [BindProperty]
    [Display(Name = "Amount (PHP)")]
    [Range(0.01, 1000000, ErrorMessage = "Enter an amount greater than 0.")]
    public decimal Amount { get; set; }

    [BindProperty]
    [Required, MaxLength(200)]
    public string Note { get; set; } = string.Empty;

    [BindProperty]
    public string? Category { get; set; }

    [BindProperty]
    [Display(Name = "Date")]
    public DateTime SpentOn { get; set; } = DateTime.Today;

    public void OnGet()
    {
        if (IsLoggedIn())
        {
            LoadExpenses();
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!IsLoggedIn())
        {
            return Challenge();
        }

        if (SpentOn.Date > DateTime.Today)
        {
            ModelState.AddModelError(nameof(SpentOn), "You can't log an expense for a future date.");
        }

        if (!ModelState.IsValid)
        {
            LoadExpenses();
            return Page();
        }

        // If the user picked one of THEIR categories, keep it. Otherwise let the AI decide.
        string userId = GetUserId();
        List<string> names = _categories.GetNames(userId);

        string? picked = names.FirstOrDefault(n => string.Equals(n, Category, StringComparison.OrdinalIgnoreCase));
        string category = picked ?? await _categorizer.CategorizeAsync(Note, names, ct);

        Expense expense = new Expense();
        expense.UserId = userId;
        expense.Amount = Amount;
        expense.Note = Note;
        expense.Category = category;
        expense.SpentOn = SpentOn;

        _db.Expenses.Add(expense);
        await _db.SaveChangesAsync(ct);

        return RedirectToPage();
    }

    public IActionResult OnPostDelete(int id)
    {
        if (!IsLoggedIn())
        {
            return Challenge();
        }

        string userId = GetUserId();

        var query = from e in _db.Expenses
                    where e.Id == id && e.UserId == userId
                    select e;

        Expense? expense = query.FirstOrDefault();

        if (expense != null)
        {
            _db.Expenses.Remove(expense);
            _db.SaveChanges();
        }

        return RedirectToPage();
    }

    private bool IsLoggedIn()
    {
        return User.Identity != null && User.Identity.IsAuthenticated;
    }

    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }

    private void LoadExpenses()
    {
        string userId = GetUserId();

        CategoryColors = _categories.GetColorMap(userId);

        var query = from e in _db.Expenses
                    where e.UserId == userId
                    orderby e.SpentOn descending, e.Id descending
                    select e;

        ExpenseList = query.ToList();
        TotalSpent = (from e in ExpenseList select e.Amount).Sum();
    }
}