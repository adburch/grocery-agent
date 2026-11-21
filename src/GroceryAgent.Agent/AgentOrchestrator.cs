using GroceryAgent.Contracts;

namespace GroceryAgent.Agent;

public class AgentOrchestrator
{
    private readonly IStoreAdapterResolver _storeAdapterResolver;

    public AgentOrchestrator(IStoreAdapterResolver storeAdapterResolver)
    {
        _storeAdapterResolver = storeAdapterResolver;
    }

    public async Task<CartResponse> ProcessShoppingListAsync(string[] items, string store)
    {
        var adapter = _storeAdapterResolver.GetAdapter(store);
        var matchedItems = new List<ItemMatch>();
        decimal total = 0;

        foreach (var itemQuery in items)
        {
            var itemMatch = await ProcessSingleItemAsync(adapter, itemQuery);
            matchedItems.Add(itemMatch);
            if (itemMatch.InStock && itemMatch.Price > 0)
            {
                total += itemMatch.Price;
            }
        }

        return await BuildCartResponseAsync(adapter, matchedItems, total);
    }

    /// <summary>
    /// Retries items using user-provided feedback. The feedback text is appended
    /// to the original search query before re-searching. The cart is cleared and
    /// rebuilt from scratch.
    /// </summary>
    public async Task<CartResponse> RetryWithFeedbackAsync(List<ItemMatch> itemsWithFeedback, string store)
    {
        var adapter = _storeAdapterResolver.GetAdapter(store);

        // Clear the previous cart so we rebuild from scratch
        await adapter.ClearCartAsync();

        var matchedItems = new List<ItemMatch>();
        decimal total = 0;

        foreach (var itemMatch in itemsWithFeedback)
        {
            // Build the retry query: original query + user feedback
            var retryQuery = string.IsNullOrWhiteSpace(itemMatch.Feedback)
                ? itemMatch.Query
                : $"{itemMatch.Query} {itemMatch.Feedback.Trim()}";

            var retried = await ProcessSingleItemAsync(adapter, retryQuery);

            // Preserve the original query and feedback on the result
            retried.Query = itemMatch.Query;
            retried.Feedback = itemMatch.Feedback;

            matchedItems.Add(retried);
            if (retried.InStock && retried.Price > 0)
            {
                total += retried.Price;
            }
        }

        return await BuildCartResponseAsync(adapter, matchedItems, total);
    }

    private async Task<ItemMatch> ProcessSingleItemAsync(IStoreAdapter adapter, string itemQuery)
    {
        // Step 1: Search the store for this item
        var searchResult = await adapter.SearchAsync(itemQuery);

        if (searchResult.Products.Count == 0)
        {
            return new ItemMatch
            {
                Query = itemQuery,
                MatchedProductId = string.Empty,
                MatchedProductName = "Not found",
                Price = 0,
                Confidence = 0,
                InStock = false
            };
        }

        // Step 2: Select the best match
        var bestMatch = SelectBestMatch(itemQuery, searchResult.Products);

        if (bestMatch is null || !bestMatch.InStock)
        {
            return new ItemMatch
            {
                Query = itemQuery,
                MatchedProductId = string.Empty,
                MatchedProductName = "Out of stock",
                Price = 0,
                Confidence = 0,
                InStock = false
            };
        }

        // Step 3: Add to cart
        var cartResult = await adapter.AddToCartAsync(bestMatch.ProductId, 1);

        if (!cartResult.Success)
        {
            return new ItemMatch
            {
                Query = itemQuery,
                MatchedProductId = bestMatch.ProductId,
                MatchedProductName = bestMatch.Name,
                Price = bestMatch.Price,
                Confidence = 0,
                InStock = false
            };
        }

        return new ItemMatch
        {
            Query = itemQuery,
            MatchedProductId = bestMatch.ProductId,
            MatchedProductName = bestMatch.Name,
            Price = bestMatch.Price,
            Confidence = CalculateConfidence(itemQuery, bestMatch),
            InStock = true
        };
    }

    private async Task<CartResponse> BuildCartResponseAsync(IStoreAdapter adapter, List<ItemMatch> matchedItems, decimal total)
    {
        // Step 4: Get final cart summary
        var cartSummary = await adapter.GetCartAsync();

        return new CartResponse
        {
            AddedItems = matchedItems,
            Total = cartSummary.Total,
            ApprovalRequired = true,
            SessionId = Guid.NewGuid().ToString("N")[..12]
        };
    }

    /// <summary>
    /// Selects the best matching product from search results using scoring logic.
    /// Prefers exact name matches, then category matches, then highest confidence by name similarity.
    /// </summary>
    private Product? SelectBestMatch(string query, List<Product> products)
    {
        if (products.Count == 0)
            return null;

        var lowerQuery = query.Trim().ToLowerInvariant();

        // Score each product
        var scored = products.Select(p => new
        {
            Product = p,
            Score = ScoreProduct(lowerQuery, p)
        })
        .Where(x => x.Score > 0)
        .OrderByDescending(x => x.Score)
        .ToList();

        if (scored.Count == 0)
            return null;

        return scored[0].Product;
    }

    /// <summary>
    /// Scores how well a product matches a search query.
    /// Higher score = better match.
    /// </summary>
    private int ScoreProduct(string query, Product product)
    {
        var score = 0;
        var lowerName = product.Name.ToLowerInvariant();
        var lowerCategory = product.Category.ToLowerInvariant();

        // Exact name match (highest priority)
        if (lowerName == query)
            score += 100;

        // Name starts with query
        else if (lowerName.StartsWith(query))
            score += 80;

        // Name contains query
        else if (lowerName.Contains(query))
            score += 60;

        // Query words all present in name
        var queryWords = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (queryWords.Length > 1 && queryWords.All(w => lowerName.Contains(w)))
            score += 50;

        // Category match
        if (lowerCategory == query || lowerCategory.Contains(query))
            score += 30;

        // Product ID contains query
        if (product.ProductId.ToLowerInvariant().Contains(query))
            score += 20;

        // Prefer in-stock items
        if (!product.InStock)
            score -= 50;

        return score;
    }

    /// <summary>
    /// Calculates a confidence score (0-1) for how well the matched product matches the original query.
    /// </summary>
    private float CalculateConfidence(string query, Product product)
    {
        var lowerQuery = query.Trim().ToLowerInvariant();
        var lowerName = product.Name.ToLowerInvariant();

        if (lowerName == lowerQuery)
            return 1.0f;

        if (lowerName.StartsWith(lowerQuery))
            return 0.9f;

        if (lowerName.Contains(lowerQuery))
            return 0.8f;

        var queryWords = lowerQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (queryWords.Length > 1 && queryWords.All(w => lowerName.Contains(w)))
            return 0.7f;

        return 0.6f;
    }
}
