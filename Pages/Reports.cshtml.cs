using System.Globalization;
using System.Security.Claims;
using GastoGuru.Data;
using GastoGuru.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using GastoGuru.Services;

namespace GastoGuru.Pages;

[Authorize]
public class ReportsModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly CategoryService _categories;

    public ReportsModel(AppDbContext db, CategoryService categories)
    {
        _db = db;
        _categories = categories;
    }

    public class MonthOption
    {
        public string Value { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }

    [BindProperty(SupportsGet = true)]
    public string? Month { get; set; }

    public string SelectedMonth { get; set; } = string.Empty;
    public string SelectedMonthText { get; set; } = string.Empty;

    public List<MonthOption> MonthOptions { get; set; } = new List<MonthOption>();

    public List<string> MonthLabels { get; set; } = new List<string>();
    public List<decimal> MonthTotals { get; set; } = new List<decimal>();

    public List<string> WeekLabels { get; set; } = new List<string>();
    public List<decimal> WeekTotals { get; set; } = new List<decimal>();

    public List<string> CategoryLabels { get; set; } = new List<string>();
    public List<decimal> CategoryTotals { get; set; } = new List<decimal>();

    public List<string> CategoryColors { get; set; } = new List<string>();

    public void OnGet()
    {
        string userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        DateTime today = DateTime.Today;
        DateTime thisMonth = new DateTime(today.Year, today.Month, 1);
        DateTime firstMonth = thisMonth.AddMonths(-5);

        var query = from e in _db.Expenses
                    where e.UserId == userId && e.SpentOn >= firstMonth
                    select e;
        List<Expense> expenses = query.ToList();

        // Monthly totals for the last 6 months
        for (int i = 0; i < 6; i++)
        {
            DateTime m = firstMonth.AddMonths(i);

            decimal total = (from e in expenses
                             where e.SpentOn.Year == m.Year && e.SpentOn.Month == m.Month
                             select e.Amount).Sum();

            MonthLabels.Add(m.ToString("MMM yyyy"));
            MonthTotals.Add(total);

            MonthOption option = new MonthOption();
            option.Value = m.ToString("yyyy-MM");
            option.Text = m.ToString("MMMM yyyy");
            MonthOptions.Add(option);
        }

        // Weekly totals for the last 8 weeks (weeks start on Monday)
        int daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
        DateTime thisWeekStart = today.Date.AddDays(-daysSinceMonday);

        for (int i = 7; i >= 0; i--)
        {
            DateTime weekStart = thisWeekStart.AddDays(-7 * i);
            DateTime weekEnd = weekStart.AddDays(7);

            decimal weekTotal = (from e in expenses
                                 where e.SpentOn >= weekStart && e.SpentOn < weekEnd
                                 select e.Amount).Sum();

            WeekLabels.Add(weekStart.ToString("MMM d"));
            WeekTotals.Add(weekTotal);
        }

        // Which month to show in the category chart
        DateTime selected = thisMonth;
        DateTime parsed;
        bool ok = DateTime.TryParseExact(Month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
        if (ok && parsed >= firstMonth && parsed <= thisMonth)
        {
            selected = parsed;
        }

        SelectedMonth = selected.ToString("yyyy-MM");
        SelectedMonthText = selected.ToString("MMMM yyyy");

        var byCategory = from e in expenses
                         where e.SpentOn.Year == selected.Year && e.SpentOn.Month == selected.Month
                         group e by e.Category into g
                         let total = (from x in g select x.Amount).Sum()
                         orderby total descending
                         select new { Name = g.Key, Total = total };

        Dictionary<string, string> colorMap = _categories.GetColorMap(userId);

        foreach (var row in byCategory)
        {
            CategoryLabels.Add(row.Name);
            CategoryTotals.Add(row.Total);
            CategoryColors.Add(colorMap.TryGetValue(row.Name, out var color) ? color : "#9aa8ae");
        }
    }
}