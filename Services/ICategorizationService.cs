public interface ICategorizationService
{
    // 'categories' is the user's own list of category names (defaults plus custom ones)
    Task<string> CategorizeAsync(string note, IReadOnlyList<string> categories, CancellationToken ct = default);
}