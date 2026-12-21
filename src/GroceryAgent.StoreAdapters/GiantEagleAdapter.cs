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

    /// <summary>
    /// Maps product IDs (from SearchAsync) to their Giant Eagle product detail URLs,
    /// so AddToCartAsync can navigate to the product page before adding to cart.
    /// </summary>
    private readonly Dictionary<string, string> _productUrlLookup = new();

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
    /// of Playwright's bundled Chromium. Less likely to be flagged by bot
    /// detection since it's the same browser you already log into.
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

    public string StoreName => _storeName;

    public bool RequiresLogin => true;

    /// <summary>
    /// Launches a visible Edge browser to Giant Eagle's login page so the user
    /// can log in manually. Call <see cref="SaveSessionAsync"/> after the user
    /// has completed login to persist the session.
    /// </summary>
    public async Task LaunchLoginBrowserAsync()
    {
        Log("LaunchLoginBrowserAsync: called");
        await EnsureInitializedAsync();

        if (_page is null)
        {
            Log("LaunchLoginBrowserAsync: page is null after initialization");
            return;
        }

        Log($"LaunchLoginBrowserAsync: navigating to {_baseUrl}/login");
        await _page.GotoAsync($"{_baseUrl}/login", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        Log($"LaunchLoginBrowserAsync: navigated, current URL={_page.Url}");
    }

    /// <summary>
    /// Launches a visible Edge browser to Giant Eagle's cart page so the user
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
        Log($"SaveSessionAsync: called, StorageStatePath={_credentials?.StorageStatePath}");

        if (string.IsNullOrEmpty(_credentials?.StorageStatePath))
        {
            Log("SaveSessionAsync: StorageStatePath is empty, cannot save");
            return false;
        }

        if (_context is null || _page is null)
        {
            Log("SaveSessionAsync: context or page is null, cannot save");
            return false;
        }

        // Verify the user is actually logged in — don't save a session from
        // the login page.
        var url = _page.Url;
        Log($"SaveSessionAsync: current page URL: {url}");
        if (url.Contains("/login", StringComparison.OrdinalIgnoreCase))
        {
            Log("SaveSessionAsync: still on /login page, refusing to save unauthenticated session");
            return false;
        }

        await StorageStateHelper.SaveStorageStateAsync(_context, _credentials.StorageStatePath);
        Log($"SaveSessionAsync: session saved to {_credentials.StorageStatePath}");
        return true;
    }

    /// <summary>
    /// Closes the browser and releases Playwright resources. After calling this,
    /// <see cref="EnsureInitializedAsync"/> will re-create the browser on the
    /// next operation.
    /// </summary>
    public async Task CloseBrowserAsync()
    {
        Log("CloseBrowserAsync: called");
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
        Log("CloseBrowserAsync: browser closed, resources released");
    }

    /// <summary>
    /// Checks whether a saved session exists on disk.
    /// </summary>
    public bool HasSavedSession()
    {
        var result = !string.IsNullOrEmpty(_credentials?.StorageStatePath) &&
               File.Exists(_credentials.StorageStatePath);
        Log($"HasSavedSession: result={result} (path={_credentials?.StorageStatePath})");
        return result;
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

        if (url.Contains("/login", StringComparison.OrdinalIgnoreCase))
        {
            Log("ValidateSessionAsync: on /login page, session expired");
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
        Log("EnsureInitializedAsync: called");
        if (_initialized)
        {
            Log("EnsureInitializedAsync: already initialized, skipping");
            return;
        }

        Log("EnsureInitializedAsync: creating Playwright instance");
        _playwright = await Microsoft.Playwright.Playwright.CreateAsync();

        var launchOptions = new BrowserTypeLaunchOptions
        {
            Headless = _headless
        };

        if (_useInstalledEdge)
        {
            Log("EnsureInitializedAsync: using installed Edge browser channel");
            launchOptions.Channel = "msedge";
        }

        Log($"EnsureInitializedAsync: launching browser (Headless={_headless}, Channel={launchOptions.Channel ?? "default"})");
        _browser = await _playwright.Chromium.LaunchAsync(launchOptions);

        var contextOptions = new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1280, Height = 720 }
        };

        var storageState = StorageStateHelper.LoadStorageState(_credentials?.StorageStatePath);
        if (storageState is not null)
        {
            Log($"EnsureInitializedAsync: loading saved session from {_credentials?.StorageStatePath}");
            contextOptions.StorageStatePath = storageState.StorageStatePath;
        }

        _context = await _browser.NewContextAsync(contextOptions);
        _page = await _context.NewPageAsync();

        _initialized = true;
        Log("EnsureInitializedAsync: initialization complete");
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
            Log($"EnsureAuthenticatedAsync: saved session exists at {_credentials.StorageStatePath}");
            // A saved session exists. Verify it's still valid by checking the
            // current page isn't showing a login prompt (session expired).
            if (_page is not null)
            {
                var url = _page.Url;
                Log($"EnsureAuthenticatedAsync: current page URL: {url}");
                if (url.Contains("/login", StringComparison.OrdinalIgnoreCase))
                {
                    // Session expired — clear the invalid file
                    Log("EnsureAuthenticatedAsync: session expired (on /login), clearing saved session file");
                    try { File.Delete(_credentials.StorageStatePath); } catch { }
                    return false;
                }
            }
            Log("EnsureAuthenticatedAsync: saved session appears valid");
            return true;
        }

        Log("EnsureAuthenticatedAsync: no saved session found");
        // No saved session. Nothing to do here — the user must log in manually
        // via LaunchLoginBrowserAsync and SaveSessionAsync.
        return false;
    }

    public async Task LoginAsync()
    {
        Log("LoginAsync: called");
        var result = await EnsureAuthenticatedAsync();
        Log($"LoginAsync: authentication result={result}");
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
        Log($"SearchAsync: called with query='{query}'");
        await EnsureInitializedAsync();
        await EnsureAuthenticatedAsync();

        // Validate the session is still active before searching
        bool sessionValid = await ValidateSessionAsync();
        if (!sessionValid)
        {
            Log("SearchAsync: session expired, returning empty result");
            return new SearchResult
            {
                Query = query,
                Store = _storeName,
                Products = new(),
                TotalCount = 0
            };
        }

        if (_page is null)
        {
            Log("SearchAsync: page is null, returning empty result");
            return new SearchResult { Query = query, Store = _storeName, Products = new(), TotalCount = 0 };
        }

        var searchUrl = $"{_baseUrl}/grocery/search?q={Uri.EscapeDataString(query)}";
        Log($"SearchAsync: navigating to {searchUrl}");

        var response = await _page.GotoAsync(searchUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        if (response is not null && response.Status != 200)
        {
            Log($"SearchAsync: non-200 status code: {response.Status}");
            return new SearchResult { Query = query, Store = _storeName, Products = new(), TotalCount = 0 };
        }

        await _page.WaitForTimeoutAsync(5000);

        await DismissCookieConsentAsync();
        await SelectStoreAsync();

        var products = new List<Product>();

        var productHeadings = _page.Locator("h3, h4");
        var headingCount = await productHeadings.CountAsync();
        Log($"SearchAsync: found {headingCount} heading elements");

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

                // Extract the product detail URL from a parent link, if present
                string? productUrl = null;
                var parentLink = heading.Locator("xpath=ancestor::a[1]");
                if (await parentLink.CountAsync() > 0)
                {
                    productUrl = await parentLink.First.GetAttributeAsync("href");
                    if (!string.IsNullOrEmpty(productUrl) && !productUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    {
                        productUrl = new Uri(new Uri(_baseUrl), productUrl).ToString();
                    }
                }

                var parent = heading.Locator("..");
                var parentText = await parent.InnerTextAsync();

                var product = ExtractProductFromText(name, parentText, query);
                if (product != null && !products.Any(p => p.ProductId == product.ProductId))
                {
                    // Store the product detail URL so AddToCartAsync can navigate to it
                    if (!string.IsNullOrEmpty(productUrl))
                    {
                        _productUrlLookup[product.ProductId] = productUrl;
                    }
                    Log($"SearchAsync: matched product '{product.Name}' price={product.Price} url={productUrl}");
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
            Log("SearchAsync: no products from headings, trying body extraction");
            products = await ExtractProductsFromBodyAsync(query);
        }

        Log($"SearchAsync: returning {products.Count} products");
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
                Log("DismissCookieConsentAsync: found cookie consent button, clicking");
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
                Log("SelectStoreAsync: found store selector button, clicking");
                await storeBtn.First.ClickAsync();
                await _page.WaitForTimeoutAsync(3000);

                var storeOptions = _page.Locator("[data-testid*='store-option' i], [class*='store-option' i], button:has-text('Select')");
                if (await storeOptions.CountAsync() > 0)
                {
                    Log("SelectStoreAsync: found store option, clicking");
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
        Log($"AddToCartAsync: called productId='{productId}' quantity={quantity}");

        if (quantity <= 0)
        {
            Log($"AddToCartAsync: invalid quantity {quantity}");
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
            Log("AddToCartAsync: session expired, returning failure");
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
            Log("AddToCartAsync: page is null, returning failure");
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
            Log($"AddToCartAsync: found {count} add-to-cart buttons");

            if (count == 0)
            {
                // Giant Eagle doesn't show add-to-cart buttons on search results.
                // Navigate to the product detail page if we have a URL stored.
                if (_productUrlLookup.TryGetValue(productId, out var productUrl))
                {
                    Log($"AddToCartAsync: navigating to product detail page: {productUrl}");
                    await _page.GotoAsync(productUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
                    await _page.WaitForTimeoutAsync(5000);

                    await DismissCookieConsentAsync();

                    addToCartButtons = _page.Locator("button:has-text('Add to cart'), button:has-text('Add'), [data-testid*='add-to-cart' i], input[type='submit'][value*='Add']");
                    count = await addToCartButtons.CountAsync();
                    Log($"AddToCartAsync: found {count} add-to-cart buttons on product page");

                    if (count == 0)
                    {
                        Log($"AddToCartAsync: no add-to-cart buttons found on product page for productId='{productId}'");
                        return new CartResult
                        {
                            Success = false,
                            ProductId = productId,
                            Quantity = quantity,
                            ErrorMessage = "No add to cart button found on product page."
                        };
                    }
                }
                else
                {
                    Log($"AddToCartAsync: no add-to-cart buttons found and no product URL stored for productId='{productId}'");
                    return new CartResult
                    {
                        Success = false,
                        ProductId = productId,
                        Quantity = quantity,
                        ErrorMessage = "No add to cart button found on current page."
                    };
                }
            }

            await addToCartButtons.First.ClickAsync();
            Log($"AddToCartAsync: clicked add-to-cart button for productId='{productId}'");
            await _page.WaitForTimeoutAsync(2000);

            // Check for login prompt using separate locators (text=/regex/ is not
            // valid in a combined CSS selector).
            bool loginPromptFound = false;
            string? loginPromptText = null;

            var loginSelectors = new[]
            {
                "[data-testid*='login' i]",
                "h1:has-text('Sign in')",
                "h2:has-text('Sign in')",
                "text=/sign in/i"
            };

            foreach (var sel in loginSelectors)
            {
                try
                {
                    var loc = _page.Locator(sel);
                    if (await loc.CountAsync() > 0)
                    {
                        loginPromptText = await loc.First.InnerTextAsync();
                        loginPromptFound = true;
                        break;
                    }
                }
                catch
                {
                    // Skip selectors that fail to parse
                }
            }

            if (loginPromptFound && loginPromptText is not null)
            {
                Log($"AddToCartAsync: login prompt detected: {loginPromptText}");
                if (loginPromptText.Contains("Sign in", StringComparison.OrdinalIgnoreCase))
                {
                    Log("AddToCartAsync: login required, returning failure");
                    return new CartResult
                    {
                        Success = false,
                        ProductId = productId,
                        Quantity = quantity,
                        ErrorMessage = "Login required to add items to cart."
                    };
                }
            }

            Log($"AddToCartAsync: add-to-cart succeeded for productId='{productId}'");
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
            Log($"AddToCartAsync: exception for productId='{productId}': {ex.Message}");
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
        Log("GetCartAsync: called");
        await EnsureInitializedAsync();
        await EnsureAuthenticatedAsync();

        // Validate the session is still active before accessing cart
        bool sessionValid = await ValidateSessionAsync();
        if (!sessionValid)
        {
            Log("GetCartAsync: session expired, returning empty cart");
            return new CartSummary { Store = _storeName, Items = new() };
        }

        if (_page is null)
        {
            Log("GetCartAsync: page is null, returning empty cart");
            return new CartSummary { Store = _storeName, Items = new() };
        }

        try
        {
            await _page.GotoAsync($"{_baseUrl}/cart", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
            await _page.WaitForTimeoutAsync(3000);
            Log("GetCartAsync: navigated to cart page");

            var items = new List<CartItem>();

            var cartItemElements = _page.Locator("[data-testid*='cart-item' i], .cart-item, [class*='cartItem' i]");
            var count = await cartItemElements.CountAsync();
            Log($"GetCartAsync: found {count} cart items");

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

            Log($"GetCartAsync: returning {items.Count} items, total={items.Sum(i => i.LineTotal):C}");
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
        Log("ClearCartAsync: called");
        await EnsureInitializedAsync();

        if (_page is null) return;

        try
        {
            await _page.GotoAsync($"{_baseUrl}/cart", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
            await _page.WaitForTimeoutAsync(3000);

            var clearBtn = _page.Locator("button:has-text('Clear'), [data-testid*='clear-cart' i]");
            if (await clearBtn.CountAsync() > 0)
            {
                Log("ClearCartAsync: found clear button, clicking");
                await clearBtn.First.ClickAsync();
            }
            Log("ClearCartAsync: completed");
        }
        catch (Exception ex)
        {
#if DEBUG
            Log($"ClearCartAsync error: {ex.Message}");
#endif
        }
    }

    public async Task<CartResult> RemoveFromCartAsync(string productId)
    {
        Log($"RemoveFromCartAsync: called productId='{productId}'");
        await EnsureInitializedAsync();
        await EnsureAuthenticatedAsync();

        // Validate the session is still active before removing from cart
        bool sessionValid = await ValidateSessionAsync();
        if (!sessionValid)
        {
            Log("RemoveFromCartAsync: session expired, returning failure");
            return new CartResult
            {
                Success = false,
                ProductId = productId,
                ErrorMessage = "Session expired. Please log in again."
            };
        }

        if (_page is null)
        {
            Log("RemoveFromCartAsync: page is null, returning failure");
            return new CartResult
            {
                Success = false,
                ProductId = productId,
                ErrorMessage = "Browser not available."
            };
        }

        try
        {
            await _page.GotoAsync($"{_baseUrl}/cart", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
            await _page.WaitForTimeoutAsync(3000);
            Log("RemoveFromCartAsync: navigated to cart page");

            // Look for remove buttons associated with cart items
            var removeButtons = _page.Locator("button:has-text('Remove'), [data-testid*='remove' i], [class*='remove-item' i], button:has-text('Delete')");
            var count = await removeButtons.CountAsync();
            Log($"RemoveFromCartAsync: found {count} remove buttons");

            if (count == 0)
            {
                Log($"RemoveFromCartAsync: no remove buttons found for productId='{productId}'");
                return new CartResult
                {
                    Success = false,
                    ProductId = productId,
                    ErrorMessage = "No remove button found on cart page."
                };
            }

            await removeButtons.First.ClickAsync();
            Log($"RemoveFromCartAsync: clicked remove button for productId='{productId}'");
            await _page.WaitForTimeoutAsync(2000);

            return new CartResult
            {
                Success = true,
                ProductId = productId,
                Cart = await GetCartAsync()
            };
        }
        catch (Exception ex)
        {
            Log($"RemoveFromCartAsync: exception for productId='{productId}': {ex.Message}");
            return new CartResult
            {
                Success = false,
                ProductId = productId,
                ErrorMessage = ex.Message
            };
        }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseBrowserAsync();
    }
}