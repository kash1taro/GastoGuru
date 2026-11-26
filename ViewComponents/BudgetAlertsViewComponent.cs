using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

public class BudgetAlertsViewComponent : ViewComponent
{
    private readonly IBudgetAlertService _alerts;

    public BudgetAlertsViewComponent(IBudgetAlertService alerts)
    {
        _alerts = alerts;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Content(string.Empty);

        var alerts = await _alerts.GetAlertsAsync(userId);
        return View(alerts);
    }
}