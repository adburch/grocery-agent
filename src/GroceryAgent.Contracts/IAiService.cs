namespace GroceryAgent.Contracts;

/// <summary>
/// AI service for intent parsing and natural language understanding.
/// The NVIDIA NIM API key is never exposed through this interface — only
/// sanitized results are returned.
/// </summary>
public interface IAiService
{
    /// <summary>
    /// Parses a natural language shopping request into individual items.
    /// </summary>
    /// <param name="userInput">The user's natural language request.</param>
    /// <returns>A list of parsed shopping items.</returns>
    Task<List<string>> ParseShoppingItemsAsync(string userInput);

    /// <summary>
    /// Whether the AI service is configured and available.
    /// </summary>
    bool IsConfigured { get; }
}
