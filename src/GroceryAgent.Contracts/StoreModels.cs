namespace GroceryAgent.Contracts;

public record Product
{
    public string ProductId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public bool InStock { get; init; } = true;
    public string? ImageUrl { get; init; }
    public string? StoreSku { get; init; }
}

public record SearchResult
{
    public string Query { get; init; } = string.Empty;
    public string Store { get; init; } = string.Empty;
    public List<Product> Products { get; init; } = new();
    public int TotalCount { get; init; }
}

public record CartItem
{
    public string ProductId { get; init; } = string.Empty;
    public string ProductName { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal LineTotal => Quantity * UnitPrice;
}

public record CartSummary
{
    public string Store { get; init; } = string.Empty;
    public List<CartItem> Items { get; init; } = new();
    public decimal Total => Items.Sum(i => i.LineTotal);
    public int ItemCount => Items.Sum(i => i.Quantity);
}

public record CartResult
{
    public bool Success { get; init; }
    public string ProductId { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public string? ErrorMessage { get; init; }
    public CartSummary? Cart { get; init; }
}
