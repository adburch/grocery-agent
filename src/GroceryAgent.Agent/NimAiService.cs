using GroceryAgent.Contracts;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace GroceryAgent.Agent;

/// <summary>
/// NVIDIA NIM implementation of <see cref="IAiService"/> using Semantic Kernel.
/// The API key is injected via settings and never logged or exposed.
/// </summary>
public class NimAiService : IAiService
{
    private readonly NimSettings _settings;
    private readonly IChatCompletionService? _chatService;
    private readonly Kernel? _kernel;

    public NimAiService(NimSettings settings)
    {
        _settings = settings;

        if (!string.IsNullOrEmpty(settings.ApiKey))
        {
            var builder = Kernel.CreateBuilder();

            // NVIDIA NIM provides an OpenAI-compatible API endpoint.
            builder.AddOpenAIChatCompletion(
                modelId: _settings.Model ?? "meta/llama-3.1-8b-instruct",
                endpoint: new Uri(_settings.BaseUrl ?? "https://integrate.api.nvidia.com/v1"),
                apiKey: _settings.ApiKey);

            _kernel = builder.Build();
            _chatService = _kernel.GetRequiredService<IChatCompletionService>();
        }
    }

    public bool IsConfigured => _chatService is not null && !string.IsNullOrEmpty(_settings.ApiKey);

    public async Task<List<string>> ParseShoppingItemsAsync(string userInput)
    {
        if (_chatService is null || _kernel is null)
        {
            // Fall back to simple line splitting when AI is not configured.
            return userInput
                .Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .ToList();
        }

        try
        {
            var prompt = $"You are a shopping list assistant. " +
                $"Extract individual grocery items from the user's request. " +
                $"Return one item per line, no numbering, no bullets, no extra text.\n\n" +
                $"User request: {userInput}";

            var response = await _kernel.InvokePromptAsync(prompt);
            var text = response.ToString() ?? string.Empty;

            return text
                .Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .Select(i => i.Trim().TrimStart('-', '•', '*', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.', ' '))
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .ToList();
        }
        catch
        {
            // On any AI failure, fall back to simple parsing so the app keeps working.
            return userInput
                .Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .ToList();
        }
    }
}
