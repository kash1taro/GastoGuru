using System.Security.Claims;
using GastoGuru.Data;
using GastoGuru.Models;
using Microsoft.AspNetCore.Mvc;

namespace GastoGuru.ViewComponents;

public class DashboardSummaryViewComponent : ViewComponent
{
    private readonly AppDbContext _db;

    public DashboardSummaryViewComponent(AppDbContext db)
    {
        _db = db;
    }

    public IViewComponentResult Invoke()
    {
        string userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        DateTime today = DateTime.Today;
        DateTime monthStart = new DateTime(today.Year, today.Month, 1);

        DashboardData data = new DashboardData();

        var spentQuery = from e in _db.Expenses
                         where e.UserId == userId && e.SpentOn >= monthStart
                         select e.Amount;
        List<decimal> amounts = spentQuery.ToList();
        data.MonthTotal = amounts.Sum();

        var profileQuery = from p in _db.UserProfiles
                           where p.UserId == userId
                           select p;
        UserProfile? profile = profileQuery.FirstOrDefault();

        if (profile != null)
        {
            data.DisplayName = profile.DisplayName;
            data.MonthlyAllowance = profile.MonthlyAllowance;
            data.SavingsGoal = profile.SavingsGoal;
            data.HasAllowance = profile.MonthlyAllowance > 0;
            data.RemainingBudget = profile.MonthlyAllowance - profile.SavingsGoal - data.MonthTotal;
        }

        return View(data);
    }
}