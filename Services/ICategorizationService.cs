public interface ICategorizationService
{
    Task<string> CategorizeAsync(string note, CancellationToken ct = default);
}