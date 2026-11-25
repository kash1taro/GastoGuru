using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using GastoGuru.Data;
using GastoGuru.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GastoGuru.Pages;

[Authorize]
public class ProfileModel : PageModel
{
    private readonly AppDbContext _db;

    public ProfileModel(AppDbContext db)
    {
        _db = db;
    }

    public string AccountLabel { get; set; } = string.Empty;

    [TempData]
    public string? SavedMessage { get; set; }

    [BindProperty]
    [Display(Name = "Name")]
    [MaxLength(60)]
    public string DisplayName { get; set; } = string.Empty;

    [BindProperty]
    [Display(Name = "Monthly allowance (PHP)")]
    [Range(0, 1000000)]
    public decimal MonthlyAllowance { get; set; }

    [BindProperty]
    [Display(Name = "Monthly savings goal (PHP, optional)")]
    [Range(0, 1000000)]
    public decimal SavingsGoal { get; set; }

    public void OnGet()
    {
        SetAccountLabel();

        UserProfile? profile = FindMyProfile();
        if (profile != null)
        {
            DisplayName = profile.DisplayName;
            MonthlyAllowance = profile.MonthlyAllowance;
            SavingsGoal = profile.SavingsGoal;
        }
    }

    public IActionResult OnPost()
    {
        SetAccountLabel();

        if (SavingsGoal > MonthlyAllowance)
        {
            ModelState.AddModelError("SavingsGoal", "Your savings goal cannot be more than your allowance.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        UserProfile? profile = FindMyProfile();
        if (profile == null)
        {
            profile = new UserProfile();
            profile.UserId = GetUserId();
            _db.UserProfiles.Add(profile);
        }

        profile.DisplayName = DisplayName ?? string.Empty;
        profile.MonthlyAllowance = MonthlyAllowance;
        profile.SavingsGoal = SavingsGoal;
        _db.SaveChanges();

        SavedMessage = "Profile saved.";
        return RedirectToPage();
    }

    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }

    private UserProfile? FindMyProfile()
    {
        string userId = GetUserId();

        var query = from p in _db.UserProfiles
                    where p.UserId == userId
                    select p;

        return query.FirstOrDefault();
    }

    private void SetAccountLabel()
    {
        string name = User.Identity?.Name ?? string.Empty;
        if (name.Contains("@"))
        {
            AccountLabel = name;
        }
        else
        {
            AccountLabel = "Guest (data stays on this browser only)";
        }
    }
}