public class KeywordOnlyCategorizationService : ICategorizationService
{
    private readonly KeywordCategorizer _keywords;

    public KeywordOnlyCategorizationService(KeywordCategorizer keywords)
    {
        _keywords = keywords;
    }

    public Task<string> CategorizeAsync(string note, CancellationToken ct = default)
        => Task.FromResult(_keywords.TryCategorize(note) ?? ExpenseCategories.Others);
}