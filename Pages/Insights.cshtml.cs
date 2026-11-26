using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace GastoGuru.Pages;

[Authorize]
[EnableRateLimiting("ai")]
public class InsightsModel : PageModel
{
    private readonly IInsightsService _insights;

    public InsightsModel(IInsightsService insights)
    {
        _insights = insights;
    }

    public string InsightText { get; private set; } = "";

    public async Task OnGetAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        InsightText = await _insights.GetWeeklyInsightAsync(userId, ct);
    }
}