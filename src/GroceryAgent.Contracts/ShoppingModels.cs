using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace GroceryAgent.Contracts;

public record ShoppingListRequest
{
    public string[] Items { get; init; } = Array.Empty<string>();
    public string Store { get; init; } = string.Empty;
}

public class ItemMatch : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private string _query = string.Empty;
    public string Query
    {
        get => _query;
        set { _query = value; OnPropertyChanged(); }
    }

    private string? _feedback;
    public string? Feedback
    {
        get => _feedback;
        set { _feedback = value; OnPropertyChanged(); }
    }

    private string _matchedProductId = string.Empty;
    public string MatchedProductId
    {
        get => _matchedProductId;
        set { _matchedProductId = value; OnPropertyChanged(); }
    }

    private string _matchedProductName = string.Empty;
    public string MatchedProductName
    {
        get => _matchedProductName;
        set { _matchedProductName = value; OnPropertyChanged(); }
    }

    private decimal _price;
    public decimal Price
    {
        get => _price;
        set { _price = value; OnPropertyChanged(); OnPropertyChanged(nameof(LineTotal)); }
    }

    private float _confidence;
    public float Confidence
    {
        get => _confidence;
        set { _confidence = value; OnPropertyChanged(); }
    }

    private bool _inStock = true;
    public bool InStock
    {
        get => _inStock;
        set { _inStock = value; OnPropertyChanged(); }
    }

    private int _quantity = 1;
    public int Quantity
    {
        get => _quantity;
        set { _quantity = value; OnPropertyChanged(); OnPropertyChanged(nameof(LineTotal)); }
    }

    public decimal LineTotal => Price * Quantity;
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