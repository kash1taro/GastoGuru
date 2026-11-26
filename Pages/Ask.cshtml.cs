using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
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

    public AskModel(IAskService ask)
    {
        _ask = ask;
    }

    [BindProperty]
    [Display(Name = "Your question")]
    [Required(ErrorMessage = "Type a question first."), MaxLength(300)]
    public string Question { get; set; } = string.Empty;

    public string? Answer { get; private set; }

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
        Answer = await _ask.AskAsync(userId, Question, ct);
        return Page();
    }
}