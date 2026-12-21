using GroceryAgent.Contracts;
using System.IO;
using System.Text.RegularExpressions;

namespace GroceryAgent.Agent;

public class AgentOrchestrator
{
    private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "groceryagent-ai-debug.log");

    private readonly IStoreAdapterResolver _storeAdapterResolver;
    private readonly IAiService _aiService;

    public AgentOrchestrator(IStoreAdapterResolver storeAdapterResolver, IAiService aiService)
    {
        _storeAdapterResolver = storeAdapterResolver;
        _aiService = aiService;
    }

    private static void Log(string message)
    {
#if DEBUG
        try
        {
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch { /* ignore logging failures */ }
#endif
    }

    public async Task<CartResponse> ProcessShoppingListAsync(string[] items, string store)
    {
        Log($"[Orchestrator] ProcessShoppingListAsync: store='{store}', items={items.Length}");
        foreach (var item in items)
        {
            Log($"[Orchestrator]   item: '{item}'");
        }

        var adapter = _storeAdapterResolver.GetAdapter(store);
        var matchedItems = new List<ItemMatch>();
        decimal total = 0;

        foreach (var itemQuery in items)
        {
            var itemMatch = await ProcessSingleItemAsync(adapter, itemQuery);
            matchedItems.Add(itemMatch);
            if (itemMatch.InStock && itemMatch.Price > 0)
            {
                total += itemMatch.Price * itemMatch.Quantity;
            }
        }

        Log($"[Orchestrator] ProcessShoppingListAsync complete: matched={matchedItems.Count}, total={total:C}");
        return await BuildCartResponseAsync(adapter, matchedItems, total);
    }

    /// <summary>
    /// Retries items using user-provided feedback. The feedback text is appended
    /// to the original search query before re-searching. The cart is cleared and
    /// rebuilt from scratch.
    /// </summary>
    public async Task<CartResponse> RetryWithFeedbackAsync(List<ItemMatch> itemsWithFeedback, string store)
    {
        Log($"[Orchestrator] RetryWithFeedbackAsync: store='{store}', items={itemsWithFeedback.Count}");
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

            Log($"[Orchestrator] Retry item: original='{itemMatch.Query}' feedback='{itemMatch.Feedback}' retryQuery='{retryQuery}'");

            var retried = await ProcessSingleItemAsync(adapter, retryQuery);

            // Preserve the original query and feedback on the result
            retried.Query = itemMatch.Query;
            retried.Feedback = itemMatch.Feedback;

            matchedItems.Add(retried);
            if (retried.InStock && retried.Price > 0)
            {
                total += retried.Price * retried.Quantity;
            }
        }

        Log($"[Orchestrator] RetryWithFeedbackAsync complete: matched={matchedItems.Count}, total={total:C}");
        return await BuildCartResponseAsync(adapter, matchedItems, total);
    }

    private async Task<ItemMatch> ProcessSingleItemAsync(IStoreAdapter adapter, string itemQuery)
    {
        // Parse quantity from the query (e.g., "2 loaves of wheat bread" → quantity=2, cleanedQuery="wheat bread")
        var (cleanedQuery, quantity) = ParseQuantity(itemQuery);

        Log($"[Orchestrator] Processing: raw='{itemQuery}' cleaned='{cleanedQuery}' quantity={quantity}");

        // Step 1: Search the store for this item (using cleaned query without quantity words)
        Log($"[Orchestrator] Calling adapter.SearchAsync('{cleanedQuery}')");
        var searchResult = await adapter.SearchAsync(cleanedQuery);

        if (searchResult.Products.Count == 0)
        {
            Log($"[Orchestrator] No products found for cleaned query='{cleanedQuery}'");
            return new ItemMatch
            {
                Query = itemQuery,
                MatchedProductId = string.Empty,
                MatchedProductName = "Not found",
                Price = 0,
                Confidence = 0,
                InStock = false,
                Quantity = quantity
            };
        }

        Log($"[Orchestrator] Found {searchResult.Products.Count} products for '{cleanedQuery}'");
        foreach (var p in searchResult.Products)
        {
            Log($"[Orchestrator]   candidate: '{p.Name}' price={p.Price:F2} inStock={p.InStock} id={p.ProductId}");
        }

        // Step 2: Ask the AI to select the best product from candidates
        ProductSelection? aiSelection = null;
        bool aiSelected = false;

        if (_aiService.IsConfigured)
        {
            Log($"[Orchestrator] AI service configured, asking AI to select best product for '{cleanedQuery}'");
            var candidateSummary = string.Join("; ", searchResult.Products.Select(p => $"'{p.Name}' (${p.Price:F2})"));
            Log($"[Orchestrator]   candidates sent to AI: {candidateSummary}");

            aiSelection = await _aiService.SelectBestProductAsync(
                cleanedQuery,
                quantity,
                searchResult.Products,
                deterministicBestMatch: null);

            if (aiSelection is not null)
            {
                aiSelected = true;
                Log($"[Orchestrator] AI selected: '{aiSelection.ProductName}' quantity={aiSelection.Quantity} reasoning='{aiSelection.Reasoning}'");
            }
            else
            {
                Log($"[Orchestrator] AI returned no selection (unavailable or NONE), falling back to deterministic scoring");
            }
        }
        else
        {
            Log($"[Orchestrator] AI service not configured, falling back to deterministic scoring");
        }

        // Step 3: Fallback to deterministic scoring if AI didn't select
        Product? selectedProduct;
        int selectedQuantity;

        if (aiSelected && aiSelection is not null)
        {
            selectedProduct = searchResult.Products.FirstOrDefault(p => p.ProductId == aiSelection.ProductId);
            if (selectedProduct is null)
            {
                Log($"[Orchestrator] AI selected product ID '{aiSelection.ProductId}' not found in candidates, falling back to deterministic");
                selectedProduct = SelectBestMatch(cleanedQuery, searchResult.Products);
                selectedQuantity = quantity;
                aiSelected = false;
            }
            else
            {
                selectedQuantity = aiSelection.Quantity;
            }
        }
        else
        {
            selectedProduct = SelectBestMatch(cleanedQuery, searchResult.Products);
            selectedQuantity = quantity;
            if (selectedProduct is not null)
            {
                Log($"[Orchestrator] Deterministic selected: '{selectedProduct.Name}' quantity={selectedQuantity}");
            }
        }

        if (selectedProduct is null)
        {
            Log($"[Orchestrator] No deterministic match for '{cleanedQuery}'");
            return new ItemMatch
            {
                Query = itemQuery,
                MatchedProductId = string.Empty,
                MatchedProductName = "Not found",
                Price = 0,
                Confidence = 0,
                InStock = false,
                Quantity = quantity
            };
        }

        if (!selectedProduct.InStock)
        {
            Log($"[Orchestrator] Selected product '{selectedProduct.Name}' is out of stock");
            return new ItemMatch
            {
                Query = itemQuery,
                MatchedProductId = string.Empty,
                MatchedProductName = "Out of stock",
                Price = 0,
                Confidence = 0,
                InStock = false,
                Quantity = selectedQuantity
            };
        }

        Log($"[Orchestrator] Final selection: '{selectedProduct.Name}' price={selectedProduct.Price:F2} quantity={selectedQuantity}");

        // Step 4: Add to cart with selected quantity
        var cartResult = await adapter.AddToCartAsync(selectedProduct.ProductId, selectedQuantity);

        if (!cartResult.Success)
        {
            Log($"[Orchestrator] Add to cart failed for '{selectedProduct.Name}': {cartResult.ErrorMessage}");
            return new ItemMatch
            {
                Query = itemQuery,
                MatchedProductId = selectedProduct.ProductId,
                MatchedProductName = selectedProduct.Name,
                Price = selectedProduct.Price,
                Confidence = aiSelected ? 0.8f : CalculateConfidence(cleanedQuery, selectedProduct),
                InStock = false,
                Quantity = selectedQuantity
            };
        }

        Log($"[Orchestrator] Add to cart succeeded for '{selectedProduct.Name}' quantity={selectedQuantity}");

        return new ItemMatch
        {
            Query = itemQuery,
            MatchedProductId = selectedProduct.ProductId,
            MatchedProductName = selectedProduct.Name,
            Price = selectedProduct.Price,
            Confidence = aiSelected ? 0.9f : CalculateConfidence(cleanedQuery, selectedProduct),
            InStock = true,
            Quantity = selectedQuantity
        };
    }

    private async Task<CartResponse> BuildCartResponseAsync(IStoreAdapter adapter, List<ItemMatch> matchedItems, decimal total)
    {
        // Step 6: Get final cart summary
        Log($"[Orchestrator] BuildCartResponseAsync: calling adapter.GetCartAsync()");
        var cartSummary = await adapter.GetCartAsync();
        Log($"[Orchestrator] BuildCartResponseAsync: cart has {cartSummary.Items.Count} items, total={cartSummary.Total:C}");

        // Sync actual prices from cart items to ItemMatch objects (match by product name)
        foreach (var item in matchedItems)
        {
            var cartItem = cartSummary.Items.FirstOrDefault(c => c.ProductName == item.MatchedProductName);
            if (cartItem is not null && cartItem.UnitPrice > 0)
            {
                Log($"[Orchestrator] Syncing price for '{item.MatchedProductName}': {item.Price:F2} -> {cartItem.UnitPrice:F2}, quantity: {item.Quantity} -> {cartItem.Quantity}");
                item.Price = cartItem.UnitPrice;
                item.Quantity = cartItem.Quantity;
            }
        }

        return new CartResponse
        {
            AddedItems = matchedItems,
            Total = cartSummary.Total,
            ApprovalRequired = true,
            SessionId = Guid.NewGuid().ToString("N")[..12]
        };
    }

    /// <summary>
    /// Parses a leading quantity from a shopping query.
    /// Examples:
    ///   "2 loaves of wheat bread" → ("wheat bread", 2)
    ///   "3 gallons of milk" → ("milk", 3)
    ///   "bananas" → ("bananas", 1)
    ///   "a dozen eggs" → ("eggs", 12)
    /// </summary>
    private (string CleanedQuery, int Quantity) ParseQuantity(string itemQuery)
    {
        var trimmed = itemQuery.Trim();

        // Match a leading number optionally followed by quantity words
        var match = Regex.Match(trimmed, @"^(\d+)\s+(.+)$", RegexOptions.IgnoreCase);
        if (match.Success && int.TryParse(match.Groups[1].Value, out var qty))
        {
            var rest = match.Groups[2].Value.Trim();

            // Remove common quantity words that aren't part of the product name
            var quantityWords = new[] { "loaves", "loaf", "gallons", "gallon", "bottles", "bottle",
                "cans", "can", "boxes", "box", "packs", "pack", "bags", "bag",
                "pieces", "piece", "count", "ct", "ea", "each" };
            var restLower = rest.ToLowerInvariant();
            foreach (var word in quantityWords)
            {
                if (restLower.StartsWith(word + " "))
                {
                    rest = rest[word.Length..].Trim();
                    break;
                }
            }

            // Strip leading "of " that often follows quantity words
            // ("2 loaves of bread" → "bread", "1 gallon of milk" → "milk")
            if (rest.StartsWith("of ", StringComparison.OrdinalIgnoreCase))
            {
                rest = rest[3..].Trim();
            }

            return (rest, qty);
        }

        // Handle "a dozen" → 12
        if (trimmed.StartsWith("a dozen ", StringComparison.OrdinalIgnoreCase))
        {
            var rest = trimmed["a dozen ".Length..].Trim();
            if (rest.StartsWith("of ", StringComparison.OrdinalIgnoreCase))
            {
                rest = rest[3..].Trim();
            }
            return (rest, 12);
        }

        return (trimmed, 1);
    }

    /// <summary>
    /// Selects the best matching product from search results using scoring logic.
    /// Prefers exact name matches, then category matches, then highest confidence by name similarity.
    /// This result is passed to the AI as context/hint for final selection.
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
