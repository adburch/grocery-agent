using GroceryAgent.Contracts;
using Microsoft.SemanticKernel;

namespace GroceryAgent.Agent;

/// <summary>
/// NVIDIA NIM implementation of <see cref="IAiService"/> using Semantic Kernel.
/// The API key is injected via settings and never logged or exposed.
/// </summary>
public class NimAiService : IAiService
{
    private readonly NimSettings _settings;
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
        }
    }

    public bool IsConfigured => _kernel is not null && !string.IsNullOrEmpty(_settings.ApiKey);

    public async Task<List<string>> ParseShoppingItemsAsync(string userInput)
    {
        if (_kernel is null)
        {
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
            return userInput
                .Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .ToList();
        }
    }

    public async Task<ProductSelection?> SelectBestProductAsync(
        string query,
        int desiredQuantity,
        List<Product> candidates,
        Product? deterministicBestMatch)
    {
        if (_kernel is null || candidates.Count == 0)
        {
            return null;
        }

        try
        {
            // Build a sanitized candidate list for the AI — only safe fields.
            var candidateList = string.Join("\n", candidates.Select((p, i) =>
                $"{i + 1}. {p.Name} — ${p.Price:F2} — {(p.InStock ? "In stock" : "Out of stock")}"));

            var deterministicHint = deterministicBestMatch is not null
                ? $"The scoring algorithm's best match is: {deterministicBestMatch.Name} (${deterministicBestMatch.Price:F2}). You may agree or disagree."
                : "The scoring algorithm found no clear best match.";

            var prompt = $"You are a grocery shopping assistant helping a user select the best product.\n\n" +
                $"User wants: \"{query}\"\n" +
                $"Desired quantity: {desiredQuantity}\n\n" +
                $"Available products:\n{candidateList}\n\n" +
                $"{deterministicHint}\n\n" +
                $"Instructions:\n" +
                $"1. Choose the single best product from the list above that matches what the user wants.\n" +
                $"2. Consider whether the desired quantity ({desiredQuantity}) is reasonable for this product type.\n" +
                $"   - For example, 50 gallons of milk is unreasonable; 1 gallon is normal.\n" +
                $"   - If the quantity seems excessive, suggest a more reasonable default.\n" +
                $"3. If no product is suitable, say \"NONE\".\n" +
                $"4. Respond with exactly this format:\n" +
                $"   SELECT: <product name from the list>\n" +
                $"   QUANTITY: <number>\n" +
                $"   REASONING: <brief explanation>";

            var response = await _kernel.InvokePromptAsync(prompt);
            var text = response.ToString() ?? string.Empty;

            return ParseProductSelection(text, candidates);
        }
        catch
        {
            return null;
        }
    }

    private ProductSelection? ParseProductSelection(string response, List<Product> candidates)
    {
        var lines = response.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        string? selectedName = null;
        int quantity = 1;
        string? reasoning = null;

        foreach (var line in lines)
        {
            if (line.StartsWith("SELECT:", StringComparison.OrdinalIgnoreCase))
            {
                selectedName = line.Substring("SELECT:".Length).Trim();
            }
            else if (line.StartsWith("QUANTITY:", StringComparison.OrdinalIgnoreCase))
            {
                var qtyText = line.Substring("QUANTITY:".Length).Trim();
                if (int.TryParse(qtyText, out var qty) && qty > 0)
                {
                    quantity = qty;
                }
            }
            else if (line.StartsWith("REASONING:", StringComparison.OrdinalIgnoreCase))
            {
                reasoning = line.Substring("REASONING:".Length).Trim();
            }
        }

        if (string.IsNullOrEmpty(selectedName) || selectedName.Equals("NONE", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var matched = candidates.FirstOrDefault(c =>
            c.Name.Equals(selectedName, StringComparison.OrdinalIgnoreCase));

        if (matched is null)
        {
            return null;
        }

        return new ProductSelection
        {
            ProductId = matched.ProductId,
            ProductName = matched.Name,
            Quantity = quantity,
            Reasoning = reasoning,
            IsAiSelected = true
        };
    }
}
