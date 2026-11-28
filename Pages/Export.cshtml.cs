using System.Globalization;
using System.Security.Claims;
using System.Text;
using GastoGuru.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GastoGuru.Pages;

[Authorize]
public class ExportModel : PageModel
{
    private readonly AppDbContext _db;

    public ExportModel(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        // Only THIS user's expenses
        string userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

        var expenses = await _db.Expenses
            .Where(e => e.UserId == userId)
            .OrderByDescending(e => e.SpentOn).ThenByDescending(e => e.Id)
            .ToListAsync(ct);

        var sb = new StringBuilder();
        sb.Append("Date,Note,Category,Amount (PHP)\r\n");

        foreach (var e in expenses)
        {
            sb.Append(e.SpentOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(',')
              .Append(Csv(e.Note)).Append(',')
              .Append(Csv(e.Category)).Append(',')
              .Append(e.Amount.ToString("0.00", CultureInfo.InvariantCulture)).Append("\r\n");
        }

        // The BOM at the start makes Excel read accents and Tagalog text correctly
        byte[] bom = new UTF8Encoding(true).GetPreamble();
        byte[] body = Encoding.UTF8.GetBytes(sb.ToString());
        byte[] file = bom.Concat(body).ToArray();

        string fileName = $"gastoguru-expenses-{DateTime.Today:yyyy-MM-dd}.csv";
        return File(file, "text/csv", fileName);
    }

    private static string Csv(string? value)
    {
        value ??= string.Empty;

        // Notes are typed by users. A note like =1+1 would run as a formula
        // when the file is opened in Excel, so we neutralize it.
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0]))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
