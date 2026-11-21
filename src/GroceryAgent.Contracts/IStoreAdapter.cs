namespace GroceryAgent.Contracts;

public interface IStoreAdapter
{
    string StoreName { get; }

    /// <summary>
    /// Searches the store for products matching the query.
    /// </summary>
    Task<SearchResult> SearchAsync(string query);

    /// <summary>
    /// Adds a product to the cart.
    /// </summary>
    Task<CartResult> AddToCartAsync(string productId, int quantity);

    /// <summary>
    /// Retrieves the current cart contents and totals.
    /// </summary>
    Task<CartSummary> GetCartAsync();

    /// <summary>
    /// Clears all items from the cart.
    /// </summary>
    Task ClearCartAsync();
}
