using GroceryAgent.Contracts;

namespace GroceryAgent.Agent;

public class ShoppingListService
{
    public string[] ParseItems(string? listText)
    {
        if (string.IsNullOrWhiteSpace(listText))
        {
            return Array.Empty<string>();
        }

        return listText
            .Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(i => !string.IsNullOrWhiteSpace(i))
            .ToArray();
    }

    public CartResponse BuildMockResponse(string[] items, string store = "Whole Foods")
    {
        var random = new Random();
        var matches = new List<ItemMatch>();
        decimal total = 0;

        foreach (var item in items)
        {
            var inStock = random.NextDouble() > 0.1;
            var confidence = (float)(0.75 + random.NextDouble() * 0.25);
            var price = Math.Round((decimal)(random.NextDouble() * 10 + 2), 2);

            if (inStock)
            {
                total += price;
            }

            matches.Add(new ItemMatch
            {
                Query = item,
                MatchedProductId = $"wf-{Guid.NewGuid():N}[..8]",
                MatchedProductName = $"{store} {item.Trim().ToLowerInvariant()}",
                Price = price,
                Confidence = confidence,
                InStock = inStock
            });
        }

        return new CartResponse
        {
            AddedItems = matches,
            Total = Math.Round(total, 2),
            ApprovalRequired = true,
            SessionId = Guid.NewGuid().ToString("N")[..12]
        };
    }

    public ShoppingListRequest CreateRequest(string[] items, string store)
    {
        return new ShoppingListRequest
        {
            Items = items,
            Store = store
        };
    }
}
