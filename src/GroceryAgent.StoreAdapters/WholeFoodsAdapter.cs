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
    private IBrowserContext? _context;
    private IPage? _page;
    private readonly string _storeName = "Whole Foods";
    private readonly string _baseUrl = "https://www.wholefoodsmarket.com";
    private readonly string _almBrandId = "VUZHIFdob2xlIEZvb2Rz"; // base64 for "Whole Foods Market"
    private bool _initialized;
    private readonly WholeFoodsCredentials? _credentials;
    private bool _headless = true;
    private bool _useInstalledEdge = false;

    private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "wholefoods-debug.log");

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

    public WholeFoodsAdapter() : this(null) { }

    public WholeFoodsAdapter(WholeFoodsCredentials? credentials)
    {
        _credentials = credentials;
    }

    public string StoreName => _storeName;

    public bool RequiresLogin => true;

    /// <summary>
    /// When false, the browser window is shown so a user can manually complete
    /// login. Defaults to true (headless).
    /// </summary>
    public bool Headless
    {
        get => _headless;
        set
        {
            if (_headless != value)
            {
                _headless = value;
                // Re-initialize the browser on next operation so the new
                // headless setting takes effect.
                _initialized = false;
            }
        }
    }

    /// <summary>
    /// When true, launches the user's installed Microsoft Edge browser instead
    /// of Playwright's bundled Chromium.
    /// Defaults to false.
    /// </summary>
    public bool UseInstalledEdge
    {
        get => _useInstalledEdge;
        set
        {
            if (_useInstalledEdge != value)
            {
                _useInstalledEdge = value;
                _initialized = false;
            }
        }
    }

    /// <summary>
    /// Launches a visible Edge browser to Whole Foods' signin page so the user
    /// can log in manually. Call <see cref="SaveSessionAsync"/> after the user
    /// has completed login to persist the session.
    /// </summary>
    public async Task LaunchLoginBrowserAsync()
    {
        await EnsureInitializedAsync();

        if (_page is null) return;

        await _page.GotoAsync($"{_baseUrl}/signin", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
    }

    /// <summary>
    /// Launches a visible Edge browser to Whole Foods' cart page so the user
    /// can manually complete checkout.
    /// </summary>
    public async Task LaunchCheckoutBrowserAsync()
    {
        Log("LaunchCheckoutBrowserAsync: called");
        await EnsureInitializedAsync();

        if (_page is null)
        {
            Log("LaunchCheckoutBrowserAsync: page is null after initialization");
            return;
        }

        Log($"LaunchCheckoutBrowserAsync: navigating to {_baseUrl}/cart");
        await _page.GotoAsync($"{_baseUrl}/cart", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        Log($"LaunchCheckoutBrowserAsync: navigated, current URL={_page.Url}");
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
        // the signin page.
        var url = _page.Url;
        if (url.Contains("/signin", StringComparison.OrdinalIgnoreCase))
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

    /// <summary>
    /// Clears the saved session file so the user must re-authenticate.
    /// Called when session expiry is detected.
    /// </summary>
    public void ClearSavedSession()
    {
        if (!string.IsNullOrEmpty(_credentials?.StorageStatePath) &&
            File.Exists(_credentials.StorageStatePath))
        {
            Log($"ClearSavedSession: deleting session file at {_credentials.StorageStatePath}");
            try
            {
                File.Delete(_credentials.StorageStatePath);
            }
            catch { /* ignore delete errors */ }
        }
    }

    /// <summary>
    /// Validates whether the current browser session is still authenticated
    /// by checking if the page shows logged-in indicators or a login prompt.
    /// Returns true if authenticated, false if session appears expired.
    /// </summary>
    public async Task<bool> ValidateSessionAsync()
    {
        Log("ValidateSessionAsync: called");
        if (_page is null)
        {
            Log("ValidateSessionAsync: page is null, session not valid");
            return false;
        }

        var url = _page.Url;
        Log($"ValidateSessionAsync: current URL={url}");

        if (url.Contains("/signin", StringComparison.OrdinalIgnoreCase))
        {
            Log("ValidateSessionAsync: on /signin page, session expired");
            ClearSavedSession();
            return false;
        }

        // Look for logged-in indicators (sign out link/button)
        try
        {
            var signOutSelectors = new[]
            {
                "a:has-text('Sign out')",
                "button:has-text('Sign out')",
                "[data-testid*='sign-out' i]",
                "[data-testid*='signout' i]",
                "a:has-text('Log out')",
                "button:has-text('Log out')"
            };

            foreach (var sel in signOutSelectors)
            {
                try
                {
                    var loc = _page.Locator(sel);
                    if (await loc.CountAsync() > 0)
                    {
                        Log("ValidateSessionAsync: found sign-out indicator, session is valid");
                        return true;
                    }
                }
                catch { /* skip selectors that fail to parse */ }
            }
        }
        catch { /* ignore */ }

        // Check if login form is present (indicates not logged in)
        try
        {
            var loginInputs = _page.Locator("input[type='email'], input[type='password'], input[name*='email' i], input[name*='password' i]");
            var loginCount = await loginInputs.CountAsync();
            if (loginCount > 0)
            {
                Log($"ValidateSessionAsync: {loginCount} login input(s) found, session expired");
                ClearSavedSession();
                return false;
            }
        }
        catch { /* ignore */ }

        Log("ValidateSessionAsync: no clear sign-out indicator or login form found, assuming session may still be valid");
        return true;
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
    /// /signin), the invalid session file is cleared and false is returned.
    /// </summary>
    private async Task<bool> EnsureAuthenticatedAsync()
    {
        if (!string.IsNullOrEmpty(_credentials?.StorageStatePath) &&
            File.Exists(_credentials.StorageStatePath))
        {
            if (_page is not null)
            {
                var url = _page.Url;
                if (url.Contains("/signin", StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(_credentials.StorageStatePath); } catch { }
                    return false;
                }
            }
            return true;
        }

        return false;
    }

    public async Task LoginAsync()
    {
        await EnsureAuthenticatedAsync();
    }

    public Task<bool> LoginWithCredentialsAsync(string username, string password)
    {
        throw new NotSupportedException(
            "Whole Foods does not support credential-based login. Use LaunchLoginBrowserAsync " +
            "to open Edge for manual login, then SaveSessionAsync to persist the session.");
    }

    public async Task<SearchResult> SearchAsync(string query)
    {
        await EnsureInitializedAsync();
        await EnsureAuthenticatedAsync();

        // Validate the session is still active before searching
        bool sessionValid = await ValidateSessionAsync();
        if (!sessionValid)
        {
            Log($"Whole Foods SearchAsync: session expired, returning empty result");
            return new SearchResult
            {
                Query = query,
                Store = _storeName,
                Products = new(),
                TotalCount = 0
            };
        }

        var searchUrl = $"{_baseUrl}/alm/storefront?almBrandId={_almBrandId}&text={Uri.EscapeDataString(query)}";
        Console.WriteLine($"Whole Foods search: {searchUrl}");

        if (_page is null)
        {
            Log("Whole Foods SearchAsync: page is null, returning empty result");
            return new SearchResult { Query = query, Store = _storeName, Products = new(), TotalCount = 0 };
        }

        var response = await _page.GotoAsync(searchUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        if (response is not null && response.Status != 200)
        {
            Console.WriteLine($"Whole Foods returned status: {response.Status}");
            return new SearchResult { Query = query, Store = _storeName, Products = new(), TotalCount = 0 };
        }

        await _page.WaitForTimeoutAsync(8000);

        try
        {
            var closeBtn = _page.Locator("[data-testid='close-btn'], button:has-text('Close')");
            if (await closeBtn.CountAsync() > 0)
            {
                await closeBtn.First.ClickAsync();
                await _page.WaitForTimeoutAsync(1000);
            }
        }
        catch (Exception ex)
        {
#if DEBUG
            Log($"Whole Foods search error: {ex.Message}");
#endif
        }

        var products = new List<Product>();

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
            catch (Exception ex)
            {
#if DEBUG
                Log($"Whole Foods product loop error: {ex.Message}");
#endif
            }
        }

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
            var contentIdMatch = Regex.Match(json, "\"content-id\\\":\\s*\\\"([^\\\"]+)\\\"");
            if (!contentIdMatch.Success) return null;

            var contentId = contentIdMatch.Groups[1].Value;

            var titleMatch = Regex.Match(json, "\"title\\\":\\s*\\\"([^\\\"]+)\\\"");
            var name = titleMatch.Success ? titleMatch.Groups[1].Value : "Unknown Product";

            return new Product
            {
                ProductId = $"wf-{contentId.GetHashCode():X8}",
                Name = name,
                Category = "Grocery",
                Price = 0,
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

                if (currentName == null && !IsNavigationText(line) && !IsPriceText(line) && line.Length > 3)
                {
                    currentName = line;
                }
            }
        }
        catch (Exception ex)
        {
#if DEBUG
            Log($"Whole Foods ExtractProductsFromTextAsync error: {ex.Message}");
#endif
        }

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

        // Validate the session is still active before adding to cart
        bool sessionValid = await ValidateSessionAsync();
        if (!sessionValid)
        {
            Log("Whole Foods AddToCartAsync: session expired, returning failure");
            return new CartResult
            {
                Success = false,
                ProductId = productId,
                Quantity = quantity,
                ErrorMessage = "Session expired. Please log in again."
            };
        }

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
        await EnsureAuthenticatedAsync();

        // Validate the session is still active before accessing cart
        bool sessionValid = await ValidateSessionAsync();
        if (!sessionValid)
        {
            Log("Whole Foods GetCartAsync: session expired, returning empty cart");
            return new CartSummary { Store = _storeName, Items = new() };
        }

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
                catch (Exception ex)
                {
#if DEBUG
                    Log($"Whole Foods GetCartAsync item {i} error: {ex.Message}");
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
            Log($"Whole Foods GetCartAsync error: {ex.Message}");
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
            Log($"Whole Foods ClearCartAsync error: {ex.Message}");
#endif
        }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseBrowserAsync();
    }
}