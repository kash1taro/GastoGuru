using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using GastoGuru.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace GastoGuru.Pages;

[Authorize]
[EnableRateLimiting("ai")]
public class AskModel : PageModel
{
    private readonly IAskService _ask;
    private readonly IntentModel _intent;

    public AskModel(IAskService ask, IntentModel intent)
    {
        _ask = ask;
        _intent = intent;
    }

    [BindProperty]
    [Display(Name = "Your question")]
    [Required(ErrorMessage = "Type a question first."), MaxLength(300)]
    public string Question { get; set; } = string.Empty;

    public AskResult? Result { get; private set; }

    public double IntentAccuracy => _intent.Accuracy;
    public int IntentRows => _intent.TrainingRows;

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        Result = await _ask.AskAsync(userId, Question, ct);
        return Page();
    }
}
