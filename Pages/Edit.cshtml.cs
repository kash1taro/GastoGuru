using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using GastoGuru.Data;
using GastoGuru.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GastoGuru.Pages;

[Authorize]
public class EditModel : PageModel
{
    private readonly AppDbContext _db;

    public EditModel(AppDbContext db)
    {
        _db = db;
    }

    [BindProperty]
    public int Id { get; set; }

    [BindProperty]
    [Display(Name = "Amount (PHP)")]
    [Range(0.01, 1000000)]
    public decimal Amount { get; set; }

    [BindProperty]
    [Required, MaxLength(200)]
    public string Note { get; set; } = string.Empty;

    [BindProperty]
    public string Category { get; set; } = "Others";

    [BindProperty]
    [Display(Name = "Date")]
    public DateTime SpentOn { get; set; } = DateTime.Today;

    public IActionResult OnGet(int id)
    {
        Expense? expense = FindMyExpense(id);
        if (expense == null)
        {
            return NotFound();
        }

        Id = expense.Id;
        Amount = expense.Amount;
        Note = expense.Note;
        Category = expense.Category;
        SpentOn = expense.SpentOn;
        return Page();
    }

    public IActionResult OnPost()
    {
        if (SpentOn.Date > DateTime.Today)
        {
            ModelState.AddModelError(nameof(SpentOn), "You can't log an expense for a future date.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        Expense? expense = FindMyExpense(Id);
        if (expense == null)
        {
            return NotFound();
        }

        expense.Amount = Amount;
        expense.Note = Note;
        expense.Category = Category;
        expense.SpentOn = SpentOn;
        _db.SaveChanges();

        return RedirectToPage("/Index");
    }

    private Expense? FindMyExpense(int id)
    {
        string userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        var query = from e in _db.Expenses
                    where e.Id == id && e.UserId == userId
                    select e;

        return query.FirstOrDefault();
    }
}