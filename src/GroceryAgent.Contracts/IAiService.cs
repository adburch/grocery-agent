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
    /// Selects the best product match from store search results.
    /// The deterministic best match is provided as context/hint, but the AI
    /// makes the final decision and also validates the quantity.
    /// </summary>
    /// <param name="query">The original user query for this item.</param>
    /// <param name="desiredQuantity">The quantity the user wants.</param>
    /// <param name="candidates">Products returned by the store search.</param>
    /// <param name="deterministicBestMatch">The best match from the scoring algorithm.</param>
    /// <returns>A product selection with quantity, or null if no suitable product.</returns>
    Task<ProductSelection?> SelectBestProductAsync(
        string query,
        int desiredQuantity,
        List<Product> candidates,
        Product? deterministicBestMatch);

    /// <summary>
    /// Whether the AI service is configured and available.
    /// </summary>
    bool IsConfigured { get; }
}
