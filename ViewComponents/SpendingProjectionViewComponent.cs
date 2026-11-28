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

        return View(result);
    }
}