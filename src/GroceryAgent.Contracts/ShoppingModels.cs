namespace GroceryAgent.Contracts;

public record ShoppingListRequest
{
    public string[] Items { get; init; } = Array.Empty<string>();
    public string Store { get; init; } = string.Empty;
}

public record ItemMatch
{
    public string Query { get; init; } = string.Empty;
    public string MatchedProductId { get; init; } = string.Empty;
    public string MatchedProductName { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public float Confidence { get; init; }
    public bool InStock { get; init; } = true;
}

public record CartResponse
{
    public List<ItemMatch> AddedItems { get; init; } = new();
    public decimal Total { get; init; }
    public bool ApprovalRequired { get; init; } = true;
    public string SessionId { get; init; } = string.Empty;
}
