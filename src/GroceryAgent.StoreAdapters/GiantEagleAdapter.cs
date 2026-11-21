using System.Text.RegularExpressions;
using GroceryAgent.Contracts;
using Microsoft.Playwright;

namespace GroceryAgent.StoreAdapters;

public class GiantEagleAdapter : IStoreAdapter, IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IPage? _page;
    private readonly string _storeName = "Giant Eagle";
    private readonly string _baseUrl = "https://www.gianteagle.com";
    private bool _initialized;

    public string StoreName => _storeName;

    private async Task EnsureInitializedAsync()
    {
        if (_initialized) return;

        _playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });

        var context = await _browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1280, Height = 720 }
        });
        _page = await context.NewPageAsync();

        _initialized = true;
    }

    public async Task<SearchResult> SearchAsync(string query)
    {
        await EnsureInitializedAsync();

        if (_page is null)
        {
            return new SearchResult { Query = query, Store = _storeName, Products = new(), TotalCount = 0 };
        }

        var searchUrl = $"{_baseUrl}/grocery/search?q={Uri.EscapeDataString(query)}";
        Console.WriteLine($"Giant Eagle search: {searchUrl}");

        var response = await _page.GotoAsync(searchUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        if (response is not null && response.Status != 200)
        {
            Console.WriteLine($"Giant Eagle returned status: {response.Status}");
            return new SearchResult { Query = query, Store = _storeName, Products = new(), TotalCount = 0 };
        }

        await _page.WaitForTimeoutAsync(5000);

        // Dismiss cookie consent dialog
        await DismissCookieConsentAsync();

        // Select a store to enable pricing
        await SelectStoreAsync();

        var products = new List<Product>();

        // Extract products from heading elements (product names are in h3/h4)
        var productHeadings = _page.Locator("h3, h4");
        var headingCount = await productHeadings.CountAsync();

        for (int i = 0; i < headingCount; i++)
        {
            try
            {
                var heading = productHeadings.Nth(i);
                var name = await heading.InnerTextAsync();

                if (string.IsNullOrWhiteSpace(name) || IsNavigationHeading(name))
                    continue;

                // Skip if this looks like a section header, not a product
                if (name.Length < 5 || name.Length > 200)
                    continue;

                // Try to find the size/price near this heading
                var parent = heading.Locator("..");
                var parentText = await parent.InnerTextAsync();

                var product = ExtractProductFromText(name, parentText, query);
                if (product != null && !products.Any(p => p.ProductId == product.ProductId))
                {
                    products.Add(product);
                }
            }
            catch { /* skip malformed entries */ }
        }

        // If no products found from headings, try body text extraction
        if (products.Count == 0)
        {
            products = await ExtractProductsFromBodyAsync(query);
        }

        return new SearchResult
        {
            Query = query,
            Store = _storeName,
            Products = products,
            TotalCount = products.Count
        };
    }

    private async Task DismissCookieConsentAsync()
    {
        try
        {
            var closeBtn = _page!.Locator("button:has-text('Close'), [data-testid*='close' i], .cookie-close, button:has-text('Accept'), button:has-text('I Agree')");
            if (await closeBtn.CountAsync() > 0)
            {
                await closeBtn.First.ClickAsync();
                await _page.WaitForTimeoutAsync(1000);
            }
        }
        catch { /* ignore */ }
    }

    private async Task SelectStoreAsync()
    {
        try
        {
            var storeBtn = _page!.Locator("button:has-text('Select a Store'), button:has-text('Select Store')");
            if (await storeBtn.CountAsync() > 0)
            {
                await storeBtn.First.ClickAsync();
                await _page.WaitForTimeoutAsync(3000);

                // Look for a default/first store option in the store selector modal
                var storeOptions = _page.Locator("[data-testid*='store-option' i], [class*='store-option' i], button:has-text('Select')");
                if (await storeOptions.CountAsync() > 0)
                {
                    await storeOptions.First.ClickAsync();
                    await _page.WaitForTimeoutAsync(3000);
                }
            }
        }
        catch { /* ignore - store selection is optional for search */ }
    }

    private Product? ExtractProductFromText(string name, string contextText, string query)
    {
        try
        {
            // Extract size and price from context
            // Giant Eagle format: "1 gl ($5.39/gl)" or "32 fl. oz (6¢/fl. oz)"
            var sizePriceMatch = Regex.Match(contextText, @"(\d+(?:\.\d+)?\s*(?:gl|gal|oz|fl\.?\s*oz|lb|ea|ct|count))\s*\(\$?([\d.]+)/[^)]+\)");
            var price = 0m;
            var size = string.Empty;

            if (sizePriceMatch.Success)
            {
                size = sizePriceMatch.Groups[1].Value;
                var priceStr = sizePriceMatch.Groups[2].Value;
                if (decimal.TryParse(priceStr, out var parsedPrice))
                    price = parsedPrice;
            }

            // Also try simpler price pattern
            if (price == 0)
            {
                var simplePriceMatch = Regex.Match(contextText, @"\$([\d.]+)");
                if (simplePriceMatch.Success)
                    decimal.TryParse(simplePriceMatch.Groups[1].Value, out price);
            }

            var productId = $"ge-{name.GetHashCode():X8}";

            return new Product
            {
                ProductId = productId,
                Name = name.Trim(),
                Category = "Grocery",
                Price = price,
                InStock = true,
                StoreSku = size
            };
        }
        catch
        {
            return null;
        }
    }

    private async Task<List<Product>> ExtractProductsFromBodyAsync(string query)
    {
        var products = new List<Product>();

        try
        {
            var bodyText = await _page!.Locator("body").InnerTextAsync();
            var lines = bodyText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            string? currentName = null;

            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();

                if (IsNavigationText(line)) continue;

                // Giant Eagle product pattern: Name\nSize Price\nSNAP Eligible
                if (currentName == null && !IsNavigationText(line) && !IsPriceLine(line) && line.Length > 5 && line.Length < 200)
                {
                    // Skip common non-product text
                    if (IsSectionHeader(line)) continue;
                    currentName = line;
                    continue;
                }

                // If we have a name and this line has price info, create product
                if (currentName != null && Regex.IsMatch(line, @"\$[\d.]+|¢/\w+|gl|gal|oz|fl\.?\s*oz|lb"))
                {
                    var price = ExtractPriceFromLine(line);
                    var size = ExtractSizeFromLine(line);

                    products.Add(new Product
                    {
                        ProductId = $"ge-{products.Count}",
                        Name = currentName.Trim(),
                        Category = "Grocery",
                        Price = price,
                        InStock = true,
                        StoreSku = size
                    });
                    currentName = null;
                }
            }
        }
        catch { /* ignore */ }

        return products;
    }

    private decimal ExtractPriceFromLine(string line)
    {
        var match = Regex.Match(line, @"\$([\d.]+)");
        if (match.Success && decimal.TryParse(match.Groups[1].Value, out var price))
            return price;
        return 0;
    }

    private string ExtractSizeFromLine(string line)
    {
        var match = Regex.Match(line, @"(\d+(?:\.\d+)?\s*(?:gl|gal|oz|fl\.?\s*oz|lb|ea|ct))");
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private bool IsNavigationHeading(string name)
    {
        var navKeywords = new[]
        {
            "sort by", "category", "brand", "dietary", "deals", "our brands",
            "show more", "see more", "filter", "results", "showing"
        };

        var lower = name.ToLowerInvariant();
        return navKeywords.Any(k => lower.Contains(k)) || lower.Length < 3;
    }

    private bool IsNavigationText(string text)
    {
        var navKeywords = new[]
        {
            "skip", "home", "giant eagle", "find a store", "sign in", "account",
            "cart", "weekly ad", "gift cards", "catering", "meal planning",
            "pharmacy", "shop", "save", "reorder", "search products",
            "no results found", "items in cart", "sort by", "category",
            "brand", "dietary", "deals", "our brands", "show more",
            "select store", "to see prices", "snap eligible",
            "black friday", "shop now", "myperks", "privacy notice",
            "manage preferences", "cookies", "tracking"
        };

        var lower = text.ToLowerInvariant();
        return navKeywords.Any(k => lower.Contains(k)) || lower.Length < 2;
    }

    private bool IsPriceLine(string text)
    {
        return Regex.IsMatch(text, @"^\$[\d.]+") ||
               Regex.IsMatch(text, @"^\d+/\w+$") ||
               Regex.IsMatch(text, @"^\d+¢") ||
               text == "SNAP Eligible";
    }

    private bool IsSectionHeader(string text)
    {
        var headers = new[] { "deals", "our brands", "category", "brand", "dietary" };
        return headers.Contains(text.ToLowerInvariant());
    }

    public async Task<CartResult> AddToCartAsync(string productId, int quantity)
    {
        if (quantity <= 0)
        {
            return new CartResult
            {
                Success = false,
                ProductId = productId,
                Quantity = quantity,
                ErrorMessage = "Quantity must be greater than zero."
            };
        }

        await EnsureInitializedAsync();

        if (_page is null)
        {
            return new CartResult
            {
                Success = false,
                ProductId = productId,
                Quantity = quantity,
                ErrorMessage = "Browser not available."
            };
        }

        try
        {
            // Try to find add to cart button on current page
            var addToCartButtons = _page.Locator("button:has-text('Add to cart'), button:has-text('Add'), [data-testid*='add-to-cart' i], input[type='submit'][value*='Add']");
            var count = await addToCartButtons.CountAsync();

            if (count == 0)
            {
                return new CartResult
                {
                    Success = false,
                    ProductId = productId,
                    Quantity = quantity,
                    ErrorMessage = "No add to cart button found on current page."
                };
            }

            await addToCartButtons.First.ClickAsync();
            await _page.WaitForTimeoutAsync(2000);

            // Check if login is required
            var loginPrompt = _page.Locator("[data-testid*='login' i], h1:has-text('Sign in'), h2:has-text('Sign in'), text=/sign in/i");
            if (await loginPrompt.CountAsync() > 0)
            {
                var loginText = await loginPrompt.First.InnerTextAsync();
                if (loginText.Contains("Sign in", StringComparison.OrdinalIgnoreCase))
                {
                    return new CartResult
                    {
                        Success = false,
                        ProductId = productId,
                        Quantity = quantity,
                        ErrorMessage = "Login required to add items to cart."
                    };
                }
            }

            return new CartResult
            {
                Success = true,
                ProductId = productId,
                Quantity = quantity,
                Cart = await GetCartAsync()
            };
        }
        catch (Exception ex)
        {
            return new CartResult
            {
                Success = false,
                ProductId = productId,
                Quantity = quantity,
                ErrorMessage = ex.Message
            };
        }
    }

    public async Task<CartSummary> GetCartAsync()
    {
        await EnsureInitializedAsync();

        if (_page is null)
        {
            return new CartSummary { Store = _storeName, Items = new() };
        }

        try
        {
            await _page.GotoAsync($"{_baseUrl}/cart", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
            await _page.WaitForTimeoutAsync(3000);

            var items = new List<CartItem>();

            var cartItemElements = _page.Locator("[data-testid*='cart-item' i], .cart-item, [class*='cartItem' i]");
            var count = await cartItemElements.CountAsync();

            for (int i = 0; i < count; i++)
            {
                try
                {
                    var element = cartItemElements.Nth(i);
                    var name = await element.Locator("h1, h2, h3, [class*='title' i], [class*='name' i]").First.InnerTextAsync();
                    var priceText = await element.Locator("text=/\\$\\d+/").First.InnerTextAsync();
                    var priceMatch = Regex.Match(priceText, @"\$(\d+\.\d{2})");
                    var price = priceMatch.Success ? decimal.Parse(priceMatch.Groups[1].Value) : 0;

                    items.Add(new CartItem
                    {
                        ProductId = $"ge-{i}",
                        ProductName = name.Trim(),
                        Quantity = 1,
                        UnitPrice = price
                    });
                }
                catch { /* skip */ }
            }

            return new CartSummary
            {
                Store = _storeName,
                Items = items
            };
        }
        catch
        {
            return new CartSummary { Store = _storeName, Items = new() };
        }
    }

    public async Task ClearCartAsync()
    {
        await EnsureInitializedAsync();

        if (_page is null) return;

        try
        {
            await _page.GotoAsync($"{_baseUrl}/cart", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
            await _page.WaitForTimeoutAsync(3000);

            var clearBtn = _page.Locator("button:has-text('Clear'), [data-testid*='clear-cart' i]");
            if (await clearBtn.CountAsync() > 0)
            {
                await clearBtn.First.ClickAsync();
            }
        }
        catch { /* ignore */ }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_page?.IsClosed ?? false)
        {
            try { await _page.CloseAsync(); } catch { }
        }
        if (_browser?.IsConnected ?? false)
        {
            try { await _browser.CloseAsync(); } catch { }
        }
        if (_playwright is not null)
        {
            try { _playwright.Dispose(); } catch { }
        }
    }
}
