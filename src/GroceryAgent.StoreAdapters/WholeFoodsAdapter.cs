using System.IO;
using System.Text.RegularExpressions;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters.Auth;
using Microsoft.Playwright;

namespace GroceryAgent.StoreAdapters;

public class WholeFoodsAdapter : IStoreAdapter, IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IPage? _page;
    private readonly string _storeName = "Whole Foods";
    private readonly string _baseUrl = "https://www.wholefoodsmarket.com";
    private readonly string _almBrandId = "VUZHIFdob2xlIEZvb2Rz"; // base64 for "Whole Foods Market"
    private bool _initialized;
    private readonly WholeFoodsCredentials? _credentials;

    public WholeFoodsAdapter() : this(null) { }

    public WholeFoodsAdapter(WholeFoodsCredentials? credentials)
    {
        _credentials = credentials;
    }

    public string StoreName => _storeName;

    public bool RequiresLogin => true;

    public Task LoginAsync() => EnsureAuthenticatedAsync();

    private async Task EnsureInitializedAsync()
    {
        if (_initialized) return;

        _playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });

        var contextOptions = new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1280, Height = 720 }
        };

        // Reuse a previously saved authenticated session so the password is not
        // re-entered on every run. Credentials never leave this adapter layer.
        var storageState = StorageStateHelper.LoadStorageState(_credentials?.StorageStatePath);
        if (storageState is not null)
        {
            contextOptions.StorageStatePath = storageState.StorageStatePath;
        }

        var context = await _browser.NewContextAsync(contextOptions);
        _page = await context.NewPageAsync();

        _initialized = true;
    }

    /// <summary>
    /// Best-effort authentication using configured credentials. The AI orchestrator
    /// never sees the username or password; they are only used here inside the
    /// store-adapter layer. If a storage-state session is already active, nothing
    /// is done.
    /// </summary>
    private async Task EnsureAuthenticatedAsync(WholeFoodsCredentials? credentialsOverride = null)
    {
        var creds = credentialsOverride ?? _credentials;

        if (creds is null ||
            (string.IsNullOrEmpty(creds.Username) && string.IsNullOrEmpty(creds.Password)))
        {
            return;
        }

        if (!string.IsNullOrEmpty(creds.StorageStatePath) &&
            File.Exists(creds.StorageStatePath))
        {
            return;
        }

        try
        {
            if (_page is null) return;

            await _page.GotoAsync($"{_baseUrl}/signin", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });

            var email = _page.Locator("input[type='email'], input[name='email'], input[id*='email' i]").First;
            var password = _page.Locator("input[type='password'], input[name='password'], input[id*='password' i]").First;

            if (await email.CountAsync() > 0 && await password.CountAsync() > 0)
            {
                await email.FillAsync(creds.Username!);
                await password.FillAsync(creds.Password!);

                var submit = _page.Locator("button:has-text('Sign in'), button[type='submit'], input[type='submit']").First;
                if (await submit.CountAsync() > 0)
                {
                    await submit.ClickAsync();
                    await _page.WaitForTimeoutAsync(2000);
                }

                // Save the session so the password isn't needed again.
                if (!string.IsNullOrEmpty(creds.StorageStatePath))
                {
                    var context = _page.Context;
                    if (context is not null)
                    {
                        await StorageStateHelper.SaveStorageStateAsync(context, creds.StorageStatePath);
                    }
                }
            }
        }
        catch { /* best-effort only; AddToCartAsync surfaces a clear error if needed */ }
    }

    /// <summary>
    /// One-time login with credentials provided at runtime (e.g., from the login dialog).
    /// The password is not stored — only the resulting browser session is saved.
    /// </summary>
    public async Task LoginWithCredentialsAsync(string username, string password)
    {
        await EnsureInitializedAsync();

        var tempCreds = new WholeFoodsCredentials
        {
            Username = username,
            Password = password,
            StorageStatePath = _credentials?.StorageStatePath
        };

        await EnsureAuthenticatedAsync(tempCreds);
    }

    public async Task<SearchResult> SearchAsync(string query)
    {
        await EnsureInitializedAsync();

        if (_page is null)
        {
            return new SearchResult { Query = query, Store = _storeName, Products = new(), TotalCount = 0 };
        }

        var searchUrl = $"{_baseUrl}/alm/storefront?almBrandId={_almBrandId}&text={Uri.EscapeDataString(query)}";
        Console.WriteLine($"Whole Foods search: {searchUrl}");

        var response = await _page.GotoAsync(searchUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        if (response is not null && response.Status != 200)
        {
            Console.WriteLine($"Whole Foods returned status: {response.Status}");
            return new SearchResult { Query = query, Store = _storeName, Products = new(), TotalCount = 0 };
        }

        await _page.WaitForTimeoutAsync(8000);

        // Close any login prompt that might be blocking
        try
        {
            var closeBtn = _page.Locator("[data-testid='close-btn'], button:has-text('Close')");
            if (await closeBtn.CountAsync() > 0)
            {
                await closeBtn.First.ClickAsync();
                await _page.WaitForTimeoutAsync(1000);
            }
        }
        catch { /* ignore */ }

        var products = new List<Product>();

        // Extract products from data-card-context-json attributes
        var contextElements = _page.Locator("[data-card-context-json]");
        var contextCount = await contextElements.CountAsync();

        for (int i = 0; i < contextCount; i++)
        {
            try
            {
                var json = await contextElements.Nth(i).GetAttributeAsync("data-card-context-json");
                if (string.IsNullOrEmpty(json)) continue;

                var product = ParseProductFromContext(json, query);
                if (product != null && !products.Any(p => p.ProductId == product.ProductId))
                {
                    products.Add(product);
                }
            }
            catch { /* skip malformed entries */ }
        }

        // If no products from context JSON, try extracting from visible text
        if (products.Count == 0)
        {
            products = await ExtractProductsFromTextAsync(query);
        }

        return new SearchResult
        {
            Query = query,
            Store = _storeName,
            Products = products,
            TotalCount = products.Count
        };
    }

    private Product? ParseProductFromContext(string json, string query)
    {
        try
        {
            // Extract content-id from link parameters
            var contentIdMatch = Regex.Match(json, "\"content-id\\\":\\s*\\\"([^\\\"]+)\\\"");
            if (!contentIdMatch.Success) return null;

            var contentId = contentIdMatch.Groups[1].Value;

            // Extract product name
            var titleMatch = Regex.Match(json, "\"title\\\":\\s*\\\"([^\\\"]+)\\\"");
            var name = titleMatch.Success ? titleMatch.Groups[1].Value : "Unknown Product";

            // Check if product name is relevant to the query
            if (!name.ToLowerInvariant().Contains(query.ToLowerInvariant()) &&
                !query.ToLowerInvariant().Contains(name.ToLowerInvariant().Split(' ')[0]))
            {
                // Still include it - it's a search result from the store
            }

            return new Product
            {
                ProductId = $"wf-{contentId.GetHashCode():X8}",
                Name = name,
                Category = "Grocery",
                Price = 0, // Price not in context JSON
                InStock = true,
                StoreSku = contentId
            };
        }
        catch
        {
            return null;
        }
    }

    private async Task<List<Product>> ExtractProductsFromTextAsync(string query)
    {
        var products = new List<Product>();

        try
        {
            var bodyText = await _page!.Locator("body").InnerTextAsync();
            var lines = bodyText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            string? currentName = null;
            decimal? currentPrice = null;

            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();

                if (IsNavigationText(line)) continue;

                // Check if this line is a price
                var priceMatch = Regex.Match(line, @"^\$(\d+\.\d{2})$");
                if (priceMatch.Success)
                {
                    currentPrice = decimal.Parse(priceMatch.Groups[1].Value);

                    if (currentName != null && currentPrice.HasValue)
                    {
                        products.Add(new Product
                        {
                            ProductId = $"wf-{products.Count}",
                            Name = currentName,
                            Category = "Grocery",
                            Price = currentPrice.Value,
                            InStock = true
                        });
                        currentName = null;
                        currentPrice = null;
                    }
                    continue;
                }

                // Potential product name
                if (currentName == null && !IsNavigationText(line) && !IsPriceText(line) && line.Length > 3)
                {
                    currentName = line;
                }
            }
        }
        catch { /* ignore */ }

        return products;
    }

    private bool IsNavigationText(string text)
    {
        var navKeywords = new[]
        {
            "skip", "home", "whole foods market", "find a store", "sign in", "account",
            "cart", "grocery pickup", "weekly sales", "catering", "recipes", "deals",
            "see more", "previous page", "next page", "shop all", "save on",
            "join prime", "free grocery", "shop with prime", "online prices",
            "terms apply", "get an extra", "learn more", "shop brands",
            "explore now", "promotions", "shopping", "browse in-store",
            "amazon prime", "gift cards", "special diets", "tips and ideas",
            "order online", "mission in action", "responsible sourcing",
            "quality standards", "community giving", "environmental",
            "about", "our values", "departments", "information", "careers",
            "newsroom", "need help", "visit customer care", "connect with us",
            "facebook", "x, formerly", "instagram", "tiktok", "threads",
            "sign up for email", "copyright", "privacy notice", "your ads",
            "conditions of use", "consumer health", "site map", "site information",
            "legal", "corporate policies", "first delivery free", "on orders",
            "× close", "test:", "amzn-", "nav-", "a-", "sp-", "pldn-",
            "add-to-cart-btn", "sparkle-container", "mo-wp", "amzn-box-inner",
            "add to cart"
        };

        var lower = text.ToLowerInvariant();
        return navKeywords.Any(k => lower.Contains(k)) || lower.Length < 2;
    }

    private bool IsPriceText(string text)
    {
        return Regex.IsMatch(text, @"^\$?\d+(\.\d{2})?$") ||
               Regex.IsMatch(text, @"^\d+/\w+$") ||
               Regex.IsMatch(text, @"^\d+% off$");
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
        await EnsureAuthenticatedAsync();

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
            // Try to find add to cart button
            var addToCartButtons = _page.Locator("button.add-to-cart-btn, [data-testid*='add-to-cart' i], button:has-text('Add to cart')");
            var count = await addToCartButtons.CountAsync();

            if (count == 0)
            {
                return new CartResult
                {
                    Success = false,
                    ProductId = productId,
                    Quantity = quantity,
                    ErrorMessage = "No add to cart button found on current page. Navigate to a product search results page first."
                };
            }

            await addToCartButtons.First.ClickAsync();
            await _page.WaitForTimeoutAsync(2000);

            // Check if login is required
            var loginPrompt = _page.Locator("[data-testid='login-prompt'], h1:has-text('Sign in'), h2:has-text('Sign in')");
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
                        ProductId = $"wf-{i}",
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
        if (_page is not null && !_page.IsClosed)
        {
            try { await _page.CloseAsync(); } catch { }
        }
        if (_browser is not null && _browser.IsConnected)
        {
            try { await _browser.CloseAsync(); } catch { }
        }
        if (_playwright is not null)
        {
            try { _playwright.Dispose(); } catch { }
        }
    }
}
