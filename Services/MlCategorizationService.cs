using System.Security.Claims;
using GastoGuru.Data;
using Microsoft.EntityFrameworkCore;

namespace GastoGuru.Services;

// 1) The user's own past labels (so it learns their corrections and custom categories)
// 2) The trained ML.NET model
// 3) The keyword list as a last fallback
public class MlCategorizationService : ICategorizationService
{
    private const float MinConfidence = 0.40f;

    private readonly ExpenseCategoryModel _model;
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;
    private readonly KeywordCategorizer _keywords;
    private readonly ILogger<MlCategorizationService> _logger;

    public MlCategorizationService(ExpenseCategoryModel model, AppDbContext db, IHttpContextAccessor http,
        KeywordCategorizer keywords, ILogger<MlCategorizationService> logger)
    {
        _model = model;
        _db = db;
        _http = http;
        _keywords = keywords;
        _logger = logger;
    }

    public async Task<string> CategorizeAsync(string note, IReadOnlyList<string> categories, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(note)) return ExpenseCategories.Others;

        IReadOnlyList<string> allowed = categories.Count > 0 ? categories : new[] { ExpenseCategories.Others };
        string cleaned = ExpenseCategoryModel.Clean(note);

        string? userId = _http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrEmpty(userId))
        {
            var past = await _db.Expenses
                .Where(e => e.UserId == userId)
                .OrderByDescending(e => e.Id)
                .Take(500)
                .Select(e => new { e.Note, e.Category })
                .ToListAsync(ct);

            string? remembered = past
                .Where(p => ExpenseCategoryModel.Clean(p.Note) == cleaned)
                .GroupBy(p => p.Category)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .FirstOrDefault();

            string? fromHistory = Match(allowed, remembered);
            if (fromHistory != null) return fromHistory;
        }

        try
        {
            foreach (var guess in _model.Predict(note))
            {
                if (guess.Value < MinConfidence) break;
                string? hit = Match(allowed, guess.Key);
                if (hit != null) return hit;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ML categorization failed for note: {Note}", note);
        }

        return Match(allowed, _keywords.TryCategorize(note)) ?? ExpenseCategories.Others;
    }

    private static string? Match(IReadOnlyList<string> allowed, string? name)
    {
        if (name == null) return null;
        return allowed.FirstOrDefault(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));
    }
}
