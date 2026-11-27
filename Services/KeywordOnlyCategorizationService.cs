public class KeywordOnlyCategorizationService : ICategorizationService
{
    private readonly KeywordCategorizer _keywords;

    public KeywordOnlyCategorizationService(KeywordCategorizer keywords)
    {
        _keywords = keywords;
    }

    public Task<string> CategorizeAsync(string note, IReadOnlyList<string> categories, CancellationToken ct = default)
    {
        var hit = _keywords.TryCategorize(note);

        // Only use the keyword result if the user still has that category
        var match = hit == null
            ? null
            : categories.FirstOrDefault(c => string.Equals(c, hit, StringComparison.OrdinalIgnoreCase));

        return Task.FromResult(match ?? ExpenseCategories.Others);
    }
}