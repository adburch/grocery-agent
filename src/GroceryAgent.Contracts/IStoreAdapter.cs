namespace GroceryAgent.Contracts;

public interface IStoreAdapter
{
    string StoreName { get; }

    /// <summary>
    /// Whether this store requires a login session before items can be added to cart.
    /// </summary>
    bool RequiresLogin { get; }

    /// <summary>
    /// Attempts to authenticate with the store using configured credentials.
    /// The AI orchestrator never sees the username or password.
    /// </summary>
    Task LoginAsync();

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
