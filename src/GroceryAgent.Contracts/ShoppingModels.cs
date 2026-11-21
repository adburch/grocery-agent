namespace GroceryAgent.Contracts;

public record ShoppingListRequest
{
    public string[] Items { get; init; } = Array.Empty<string>();
    public string Store { get; init; } = string.Empty;
}

public class ItemMatch
{
    public string Query { get; set; } = string.Empty;
    public string? Feedback { get; set; }
    public string MatchedProductId { get; set; } = string.Empty;
    public string MatchedProductName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public float Confidence { get; set; }
    public bool InStock { get; set; } = true;
    public int Quantity { get; set; } = 1;
}

public record ProductSelection
{
    public string ProductId { get; init; } = string.Empty;
    public string ProductName { get; init; } = string.Empty;
    public int Quantity { get; init; } = 1;
    public string? Reasoning { get; init; }
    public bool IsAiSelected { get; init; }
}

public record CartResponse
{
    public List<ItemMatch> AddedItems { get; init; } = new();
    public decimal Total { get; init; }
    public bool ApprovalRequired { get; init; } = true;
    public string SessionId { get; init; } = string.Empty;
}
