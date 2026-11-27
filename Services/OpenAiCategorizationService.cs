using System.Text.Json;
using OpenAI.Chat;

public class OpenAiCategorizationService : ICategorizationService
{
    private readonly KeywordCategorizer _keywords;
    private readonly ChatClient _chat;
    private readonly ILogger<OpenAiCategorizationService> _logger;

    public OpenAiCategorizationService(KeywordCategorizer keywords, IConfiguration config,
        ILogger<OpenAiCategorizationService> logger)
    {
        _keywords = keywords;
        _logger = logger;
        var apiKey = config["OpenAI:ApiKey"]
            ?? throw new InvalidOperationException("OpenAI:ApiKey is not configured.");
        _chat = new ChatClient("gpt-4o-mini", apiKey);
    }

    public async Task<string> CategorizeAsync(string note, IReadOnlyList<string> categories, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(note)) return ExpenseCategories.Others;

        IReadOnlyList<string> allowed = categories.Count > 0
            ? categories
            : new[] { ExpenseCategories.Others };

        // 1. Cheap keyword check first (only if the user still has that category)
        var hit = MatchAllowed(allowed, _keywords.TryCategorize(note));
        if (hit != null) return hit;

        // 2. Fall back to the model, limited to this user's categories
        try
        {
            var options = new ChatCompletionOptions
            {
                ResponseFormat = ChatResponseFormat.CreateJsonSchemaFormat(
                    jsonSchemaFormatName: "expense_category",
                    jsonSchema: BuildSchema(allowed),
                    jsonSchemaIsStrict: true),
                Temperature = 0
            };

            var messages = new ChatMessage[]
            {
                new SystemChatMessage(
                    "You classify a Filipino student's expense note into exactly one of the allowed categories. " +
                    "Notes may be in English, Tagalog, or Taglish. " +
                    "Choose the best match, and use 'Others' if unsure."),
                new UserChatMessage(note)
            };

            ChatCompletion result = await _chat.CompleteChatAsync(messages, options, ct);
            using var doc = JsonDocument.Parse(result.Content[0].Text);
            var category = doc.RootElement.GetProperty("category").GetString();

            return MatchAllowed(allowed, category) ?? ExpenseCategories.Others;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OpenAI categorization failed for note: {Note}", note);
            return ExpenseCategories.Others; // never block saving an expense
        }
    }

    private static string? MatchAllowed(IReadOnlyList<string> allowed, string? name)
    {
        if (name == null) return null;
        return allowed.FirstOrDefault(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));
    }

    private static BinaryData BuildSchema(IReadOnlyList<string> allowed)
    {
        var schema = new
        {
            type = "object",
            properties = new { category = new { type = "string", @enum = allowed } },
            required = new[] { "category" },
            additionalProperties = false
        };
        return BinaryData.FromString(JsonSerializer.Serialize(schema));
    }
}