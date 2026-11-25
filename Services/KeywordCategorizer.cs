using System.Text.RegularExpressions;

public class KeywordCategorizer
{
    private static readonly Dictionary<string, string[]> Keywords = new()
    {
        [ExpenseCategories.Food] = new[] { "jollibee", "mcdo", "mcdonalds", "lunch", "dinner",
            "breakfast", "snack", "meryenda", "coffee", "milk tea", "rice", "ulam", "carinderia", "turo-turo" },
        [ExpenseCategories.Transport] = new[] { "jeep", "jeepney", "fare", "tricycle", "trike",
            "bus", "grab", "angkas", "habal", "mrt", "lrt", "gas", "parking" },
        [ExpenseCategories.SchoolSupplies] = new[] { "notebook", "pen", "paper", "printing",
            "print", "xerox", "photocopy", "folder", "bond paper", "calculator", "book" },
        [ExpenseCategories.LoadInternet] = new[] { "load", "gcash load", "data", "wifi", "internet",
            "globe", "smart", "tm", "gomo", "promo" },
        [ExpenseCategories.Entertainment] = new[] { "movie", "cinema", "netflix", "spotify",
            "game", "games", "mobile legends", "ml", "concert", "videoke", "outing" },
        [ExpenseCategories.Bills] = new[] { "rent", "boarding", "electric", "water bill",
            "bill", "tuition", "laundry" },
    };

    // Returns null when nothing matches, so the caller can fall back to OpenAI.
    public string? TryCategorize(string note)
    {
        if (string.IsNullOrWhiteSpace(note)) return null;
        var text = note.ToLowerInvariant();

        foreach (var (category, words) in Keywords)
            foreach (var word in words)
                if (Regex.IsMatch(text, $@"\b{Regex.Escape(word)}\b"))
                    return category;

        return null;
    }
}