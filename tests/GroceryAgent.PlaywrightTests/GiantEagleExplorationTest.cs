using Microsoft.Playwright;
using Xunit;

namespace GroceryAgent.PlaywrightTests;

public class GiantEagleExplorationTest
{
    [Fact]
    public async Task ExploreGiantEagleStoreSelector()
    {
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        var page = await browser.NewPageAsync();

        var searchUrl = "https://www.gianteagle.com/grocery/search?q=milk";
        var response = await page.GotoAsync(searchUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        Console.WriteLine($"Response status: {response?.Status}");

        await page.WaitForTimeoutAsync(5000);

        // Dismiss cookie consent
        try
        {
            var closeBtn = page.Locator("button:has-text('Close'), [data-testid*='close' i], .cookie-close, button:has-text('Accept')");
            if (await closeBtn.CountAsync() > 0)
            {
                await closeBtn.First.ClickAsync();
                await page.WaitForTimeoutAsync(2000);
            }
        }
        catch { }

        // Look for store selector in header or anywhere
        var storeSelectors = new[]
        {
            "button:has-text('Select Store')",
            "button:has-text('Select a Store')",
            "[data-testid*='store' i]",
            "[class*='store-selector' i]",
            "[class*='store-picker' i]",
            "[class*='location' i]",
            "text='Select store'",
            "a:has-text('Store')",
            "button:has-text('Store')"
        };

        foreach (var sel in storeSelectors)
        {
            var count = await page.Locator(sel).CountAsync();
            if (count > 0)
            {
                Console.WriteLine($"Selector '{sel}': {count} elements");
            }
        }

        // Look at all buttons on the page
        var allButtons = page.Locator("button");
        var buttonCount = await allButtons.CountAsync();
        Console.WriteLine($"\nTotal buttons: {buttonCount}");
        for (int i = 0; i < Math.Min(buttonCount, 30); i++)
        {
            try
            {
                var text = await allButtons.Nth(i).InnerTextAsync();
                if (!string.IsNullOrWhiteSpace(text))
                    Console.WriteLine($"  Button {i}: {text.Substring(0, Math.Min(80, text.Length))}");
            }
            catch { }
        }

        // Look for links with store in href
        var storeLinks = page.Locator("a[href*='store' i]");
        var linkCount = await storeLinks.CountAsync();
        Console.WriteLine($"\nStore links: {linkCount}");
        for (int i = 0; i < Math.Min(linkCount, 10); i++)
        {
            try
            {
                var href = await storeLinks.Nth(i).GetAttributeAsync("href");
                var text = await storeLinks.Nth(i).InnerTextAsync();
                Console.WriteLine($"  Link {i}: {href} - {text.Substring(0, Math.Min(50, text.Length))}");
            }
            catch { }
        }

        await page.ScreenshotAsync(new PageScreenshotOptions { Path = "ge-store-explore.png", FullPage = true });

        await browser.CloseAsync();
    }

    [Fact]
    public async Task ExploreGiantEagleProductPage()
    {
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        var page = await browser.NewPageAsync();

        // Try a product detail page
        var productUrl = "https://www.gianteagle.com/p/giant-eagle-reduced-fat-milk-2-milkfat-with-vitamin-a-d-grade-a";
        Console.WriteLine($"Navigating to: {productUrl}");
        var response = await page.GotoAsync(productUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        Console.WriteLine($"Response status: {response?.Status}");

        await page.WaitForTimeoutAsync(5000);

        var title = await page.TitleAsync();
        Console.WriteLine($"Product page title: {title}");
        Console.WriteLine($"URL: {page.Url}");

        var bodyText = await page.Locator("body").InnerTextAsync();
        Console.WriteLine($"Body (first 1500): {bodyText.Substring(0, Math.Min(1500, bodyText.Length))}");

        // Look for add to cart
        var atcButtons = page.Locator("button:has-text('Add to cart'), button:has-text('Add'), [data-testid*='add-to-cart' i], input[type='submit'][value*='Add']");
        var atcCount = await atcButtons.CountAsync();
        Console.WriteLine($"Add to cart buttons: {atcCount}");

        await page.ScreenshotAsync(new PageScreenshotOptions { Path = "ge-product-detail.png", FullPage = true });

        await browser.CloseAsync();
    }
}
