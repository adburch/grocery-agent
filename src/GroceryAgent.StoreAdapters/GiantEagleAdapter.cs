using System.IO;
using System.Text.RegularExpressions;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters.Auth;
using Microsoft.Playwright;

namespace GroceryAgent.StoreAdapters;

public class GiantEagleAdapter : IStoreAdapter, IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IBrowserContext? _context;
    private IPage? _page;
    private readonly string _storeName = "Giant Eagle";
    private readonly string _baseUrl = "https://www.gianteagle.com";
    private bool _initialized;
    private readonly GiantEagleCredentials? _credentials;
    private bool _headless = true;
    private bool _useInstalledEdge = false;

    private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "gianteagle-debug.log");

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

    public GiantEagleAdapter() : this(null) { }

    public GiantEagleAdapter(GiantEagleCredentials? credentials)
    {
        _credentials = credentials;
    }

    /// <summary>
    /// When false, the browser window is shown so a user can manually complete
    /// login. Defaults to true (headless).
    /// </summary>
    public bool Headless
    {
        get => _headless;
        set => _headless = value;
    }

    /// <summary>
    /// When true, launches the user's installed Microsoft Edge browser instead
    /// of Playwright's bundled Chromium. Less likely to be flagged by bot
    /// detection since it's the same browser you already log into.
    /// Defaults to false.
    /// </summary>
    public bool UseInstalledEdge
    {
        get => _useInstalledEdge;
        set => _useInstalledEdge = value;
    }

    public string StoreName => _storeName;

    public bool RequiresLogin => true;

    /// <summary>
    /// Launches a visible Edge browser to Giant Eagle's login page so the user
    /// can log in manually. Call <see cref="SaveSessionAsync"/> after the user
    /// has completed login to persist the session.
    /// </summary>
    public async Task LaunchLoginBrowserAsync()
    {
        await EnsureInitializedAsync();

        if (_page is null) return;

        await _page.GotoAsync($"{_baseUrl}/login", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
    }

    /// <summary>
    /// Saves the current browser session (cookies + localStorage) to the
    /// configured StorageStatePath so future runs can reuse it headlessly.
    /// Returns true if the session was saved successfully.
    /// </summary>
    public async Task<bool> SaveSessionAsync()
    {
        if (string.IsNullOrEmpty(_credentials?.StorageStatePath))
        {
            return false;
        }

        if (_context is null || _page is null)
        {
            return false;
        }

        // Verify the user is actually logged in — don't save a session from
        // the login page.
        var url = _page.Url;
        if (url.Contains("/login", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        await StorageStateHelper.SaveStorageStateAsync(_context, _credentials.StorageStatePath);
        return true;
    }

    /// <summary>
    /// Closes the browser and releases Playwright resources. After calling this,
    /// <see cref="EnsureInitializedAsync"/> will re-create the browser on the
    /// next operation.
    /// </summary>
    public async Task CloseBrowserAsync()
    {
        if (_page is not null && !_page.IsClosed)
        {
            try { await _page.CloseAsync(); } catch { }
        }
        _page = null;

        if (_browser is not null && _browser.IsConnected)
        {
            try { await _browser.CloseAsync(); } catch { }
        }
        _browser = null;

        if (_playwright is not null)
        {
            try { _playwright.Dispose(); } catch { }
        }
        _playwright = null;

        _context = null;
        _initialized = false;
    }

    /// <summary>
    /// Checks whether a saved session exists on disk.
    /// </summary>
    public bool HasSavedSession()
    {
        return !string.IsNullOrEmpty(_credentials?.StorageStatePath) &&
               File.Exists(_credentials.StorageStatePath);
    }

    private async Task EnsureInitializedAsync()
    {
        if (_initialized) return;

        _playwright = await Microsoft.Playwright.Playwright.CreateAsync();

        var launchOptions = new BrowserTypeLaunchOptions
        {
            Headless = _headless
        };

        if (_useInstalledEdge)
        {
            launchOptions.Channel = "msedge";
        }

        _browser = await _playwright.Chromium.LaunchAsync(launchOptions);

        var contextOptions = new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1280, Height = 720 }
        };

        var storageState = StorageStateHelper.LoadStorageState(_credentials?.StorageStatePath);
        if (storageState is not null)
        {
            contextOptions.StorageStatePath = storageState.StorageStatePath;
        }

        _context = await _browser.NewContextAsync(contextOptions);
        _page = await _context.NewPageAsync();

        _initialized = true;
    }

    /// <summary>
    /// Ensures the browser is authenticated. Returns true if a saved session
    /// exists and loads it. Returns false if no saved session exists — the user
    /// must call <see cref="LaunchLoginBrowserAsync"/> and
    /// <see cref="SaveSessionAsync"/> manually.
    /// If a saved session exists but appears expired (e.g. redirected back to
    /// /login), the invalid session file is cleared and false is returned.
    /// </summary>
    private async Task<bool> EnsureAuthenticatedAsync()
    {
        if (!string.IsNullOrEmpty(_credentials?.StorageStatePath) &&
            File.Exists(_credentials.StorageStatePath))
        {
            // A saved session exists. Verify it's still valid by checking the
            // current page isn't showing a login prompt (session expired).
            if (_page is not null)
            {
                var url = _page.Url;
                if (url.Contains("/login", StringComparison.OrdinalIgnoreCase))
                {
                    // Session expired — clear the invalid file
                    try { File.Delete(_credentials.StorageStatePath); } catch { }
                    return false;
                }
            }
            return true;
        }

        // No saved session. Nothing to do here — the user must log in manually
        // via LaunchLoginBrowserAsync and SaveSessionAsync.
        return false;
    }

    public async Task LoginAsync()
    {
        await EnsureAuthenticatedAsync();
    }

    /// <summary>
    /// One-time login with credentials provided at runtime. This adapter does
    /// not auto-fill credentials — the user logs in manually in the browser.
    /// </summary>
    public Task<bool> LoginWithCredentialsAsync(string username, string password)
    {
        throw new NotSupportedException(
            "Giant Eagle does not support credential-based login. Use LaunchLoginBrowserAsync " +
            "to open Edge for manual login, then SaveSessionAsync to persist the session.");
    }

    public async Task<SearchResult> SearchAsync(string query)
    {
        await EnsureInitializedAsync();
        await EnsureAuthenticatedAsync();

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

        await DismissCookieConsentAsync();
        await SelectStoreAsync();

        var products = new List<Product>();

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

                if (name.Length < 5 || name.Length > 200)
                    continue;

                var parent = heading.Locator("..");
                var parentText = await parent.InnerTextAsync();

                var product = ExtractProductFromText(name, parentText, query);
                if (product != null && !products.Any(p => p.ProductId == product.ProductId))
                {
                    products.Add(product);
                }
            }
            catch (Exception ex)
            {
#if DEBUG
                Log($"SearchAsync product loop error: {ex.Message}");
#endif
            }
        }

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
        catch (Exception ex)
        {
#if DEBUG
            Log($"DismissCookieConsentAsync error: {ex.Message}");
#endif
        }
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

                var storeOptions = _page.Locator("[data-testid*='store-option' i], [class*='store-option' i], button:has-text('Select')");
                if (await storeOptions.CountAsync() > 0)
                {
                    await storeOptions.First.ClickAsync();
                    await _page.WaitForTimeoutAsync(3000);
                }
            }
        }
        catch (Exception ex)
        {
#if DEBUG
            Log($"SelectStoreAsync error: {ex.Message}");
#endif
        }
    }

    private Product? ExtractProductFromText(string name, string contextText, string query)
    {
        try
        {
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

                if (currentName == null && !IsNavigationText(line) && !IsPriceLine(line) && line.Length > 5 && line.Length < 200)
                {
                    if (IsSectionHeader(line)) continue;
                    currentName = line;
                    continue;
                }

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
        catch (Exception ex)
        {
#if DEBUG
            Log($"ExtractProductsFromBodyAsync error: {ex.Message}");
#endif
        }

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
        await EnsureAuthenticatedAsync();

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
                catch (Exception ex)
                {
#if DEBUG
                    Log($"GetCartAsync item {i} error: {ex.Message}");
#endif
                }
            }

            return new CartSummary
            {
                Store = _storeName,
                Items = items
            };
        }
        catch (Exception ex)
        {
#if DEBUG
            Log($"GetCartAsync error: {ex.Message}");
#endif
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
        catch (Exception ex)
        {
#if DEBUG
            Log($"ClearCartAsync error: {ex.Message}");
#endif
        }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseBrowserAsync();
    }
}