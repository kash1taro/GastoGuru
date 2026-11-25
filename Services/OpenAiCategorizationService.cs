using System.Text.Json;
using OpenAI.Chat;

public class OpenAiCategorizationService : ICategorizationService
{
    private readonly KeywordCategorizer _keywords;
    private readonly ChatClient _chat;
    private readonly ILogger<OpenAiCategorizationService> _logger;

    private static readonly string Schema = $$"""
    {
      "type": "object",
      "properties": {
        "category": { "type": "string", "enum": [{{string.Join(",", ExpenseCategories.All.Select(c => $"\"{c}\""))}}] }
      },
      "required": ["category"],
      "additionalProperties": false
    }
    """;

    public OpenAiCategorizationService(KeywordCategorizer keywords, IConfiguration config,
        ILogger<OpenAiCategorizationService> logger)
    {
        _keywords = keywords;
        _logger = logger;
        var apiKey = config["OpenAI:ApiKey"]
            ?? throw new InvalidOperationException("OpenAI:ApiKey is not configured.");
        _chat = new ChatClient("gpt-4o-mini", apiKey);
    }

    public async Task<string> CategorizeAsync(string note, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(note)) return ExpenseCategories.Others;

        // 1. Cheap keyword check first (saves API calls)
        var hit = _keywords.TryCategorize(note);
        if (hit != null) return hit;

        // 2. Fall back to the model
        try
        {
            var options = new ChatCompletionOptions
            {
                ResponseFormat = ChatResponseFormat.CreateJsonSchemaFormat(
                    jsonSchemaFormatName: "expense_category",
                    jsonSchema: BinaryData.FromString(Schema),
                    jsonSchemaIsStrict: true),
                Temperature = 0
            };

            var messages = new ChatMessage[]
            {
                new SystemChatMessage(
                    "You classify a Filipino student's expense note into exactly one category. " +
                    "Notes may be in English, Tagalog, or Taglish. Use 'Others' if unsure."),
                new UserChatMessage(note)
            };

            ChatCompletion result = await _chat.CompleteChatAsync(messages, options, ct);
            using var doc = JsonDocument.Parse(result.Content[0].Text);
            var category = doc.RootElement.GetProperty("category").GetString();

            return category != null && ExpenseCategories.All.Contains(category)
                ? category
                : ExpenseCategories.Others;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OpenAI categorization failed for note: {Note}", note);
            return ExpenseCategories.Others; // never block saving an expense
        }
    }
}