using GroceryAgent.Contracts;

namespace GroceryAgent.StoreAdapters;

public class DummyStoreAdapter : IStoreAdapter
{
    private readonly List<CartItem> _cart = new();

    public string StoreName => DummyStoreProducts.StoreName;

    public bool RequiresLogin => false;

    public Task LoginAsync() => Task.CompletedTask;

    public Task<SearchResult> SearchAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Task.FromResult(new SearchResult
            {
                Query = query,
                Store = StoreName,
                Products = new List<Product>(),
                TotalCount = 0
            });
        }

        var lowerQuery = query.Trim().ToLowerInvariant();

        var matches = DummyStoreProducts.Catalog
            .Where(p => p.Name.ToLowerInvariant().Contains(lowerQuery)
                     || p.Category.ToLowerInvariant().Contains(lowerQuery)
                     || p.ProductId.ToLowerInvariant().Contains(lowerQuery))
            .ToList();

        return Task.FromResult(new SearchResult
        {
            Query = query,
            Store = StoreName,
            Products = matches,
            TotalCount = matches.Count
        });
    }

    public Task<CartResult> AddToCartAsync(string productId, int quantity)
    {
        if (quantity <= 0)
        {
            return Task.FromResult(new CartResult
            {
                Success = false,
                ProductId = productId,
                Quantity = quantity,
                ErrorMessage = "Quantity must be greater than zero."
            });
        }

        var product = DummyStoreProducts.Catalog.FirstOrDefault(p => p.ProductId == productId);

        if (product is null)
        {
            return Task.FromResult(new CartResult
            {
                Success = false,
                ProductId = productId,
                Quantity = quantity,
                ErrorMessage = $"Product '{productId}' not found."
            });
        }

        if (!product.InStock)
        {
            return Task.FromResult(new CartResult
            {
                Success = false,
                ProductId = productId,
                Quantity = quantity,
                ErrorMessage = $"Product '{product.Name}' is out of stock."
            });
        }

        var existing = _cart.FirstOrDefault(i => i.ProductId == productId);
        if (existing is not null)
        {
            _cart.Remove(existing);
            _cart.Add(new CartItem
            {
                ProductId = product.ProductId,
                ProductName = product.Name,
                Quantity = existing.Quantity + quantity,
                UnitPrice = product.Price
            });
        }
        else
        {
            _cart.Add(new CartItem
            {
                ProductId = product.ProductId,
                ProductName = product.Name,
                Quantity = quantity,
                UnitPrice = product.Price
            });
        }

        return Task.FromResult(new CartResult
        {
            Success = true,
            ProductId = productId,
            Quantity = quantity,
            Cart = GetCartSummary()
        });
    }

    public Task<CartSummary> GetCartAsync()
    {
        return Task.FromResult(GetCartSummary());
    }

    public Task ClearCartAsync()
    {
        _cart.Clear();
        return Task.CompletedTask;
    }

    private CartSummary GetCartSummary()
    {
        return new CartSummary
        {
            Store = StoreName,
            Items = _cart.ToList()
        };
    }
}
