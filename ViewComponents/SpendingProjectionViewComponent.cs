using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

public class SpendingProjectionViewComponent : ViewComponent
{
    private readonly ISpendingProjectionService _projection;

    public SpendingProjectionViewComponent(ISpendingProjectionService projection)
    {
        _projection = projection;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            return Content(string.Empty);

        var result = await _projection.GetAsync(userId);
        if (result == null)
            return Content(string.Empty);

        // Nothing spent lately and nothing this period: a forecast of PHP 0 says nothing useful
        if (result.MovingAverage == 0 && result.PeriodSpent == 0)
            return Content(string.Empty);

        return View(result);
    }
}
