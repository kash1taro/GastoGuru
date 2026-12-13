using System.Security.Claims;
using GastoGuru.Data;
using GastoGuru.Models;
using GastoGuru.Services;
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

        DashboardData data = new DashboardData();

        var profileQuery = from p in _db.UserProfiles
                           where p.UserId == userId
                           select p;
        UserProfile? profile = profileQuery.FirstOrDefault();

        string frequency = "Monthly";
        int resetDay = 1;
        if (profile != null)
        {
            frequency = AllowancePeriod.Normalize(profile.AllowanceFrequency);
            resetDay = profile.ResetDay;
            data.DisplayName = profile.DisplayName;
            data.MonthlyAllowance = profile.MonthlyAllowance;
            data.SavingsGoal = profile.SavingsGoal;
            data.HasAllowance = profile.MonthlyAllowance > 0;
        }

        DateTime start = AllowancePeriod.GetStart(frequency, resetDay, today);
        DateTime next = AllowancePeriod.GetNextReset(frequency, resetDay, today);

        var spentQuery = from e in _db.Expenses
                         where e.UserId == userId && e.SpentOn >= start && e.SpentOn < next
                         select e.Amount;
        List<decimal> amounts = spentQuery.ToList();

        // Money moved into goals this period is not spending money anymore.
        // Money taken back out of a goal counts the other way, so an emergency withdrawal is not counted twice.
        data.GoalSaved = _db.GoalEntries
            .Where(e => e.UserId == userId && e.CreatedAt >= start && e.CreatedAt < next)
            .Sum(e => (decimal?)e.Amount) ?? 0m;

        data.MonthTotal = amounts.Sum();
        data.SpentLabel = AllowancePeriod.SpentLabel(frequency);
        data.ResetText = "Resets " + next.ToString("MMM d");
        data.RemainingBudget = data.MonthlyAllowance - data.SavingsGoal - data.MonthTotal - data.GoalSaved;

        // Average spent per day since this allowance period started (including today)
        int daysElapsed = (today.Date - start.Date).Days + 1;
        if (daysElapsed < 1) daysElapsed = 1;
        data.DailyAverage = data.MonthTotal / daysElapsed;

        return View(data);
    }
}
