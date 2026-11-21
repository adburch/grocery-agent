using Microsoft.Playwright;
using System.Text.Json;
using Xunit;

namespace GroceryAgent.PlaywrightTests;

public class WholeFoodsExplorationTest
{
    [Fact]
    public async Task ExtractProductsFromSearchPage()
    {
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        var page = await browser.NewPageAsync();

        var searchUrl = "https://www.wholefoodsmarket.com/alm/storefront?almBrandId=VUZHIFdob2xlIEZvb2Rz&text=milk";
        var response = await page.GotoAsync(searchUrl, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        Console.WriteLine($"Response status: {response?.Status}");

        await page.WaitForTimeoutAsync(10000);

        var title = await page.TitleAsync();
        Console.WriteLine($"Page title: {title}");
        Console.WriteLine($"URL: {page.Url}");

        // Get all text content
        var bodyText = await page.Locator("body").InnerTextAsync();
        await File.WriteAllTextAsync("wfm-milk-body.txt", bodyText);
        Console.WriteLine($"Body text length: {bodyText.Length}");
        Console.WriteLine($"First 2000 chars:\n{bodyText.Substring(0, Math.Min(2000, bodyText.Length))}");

        // Try to evaluate JS to find product cards
        var productData = await page.EvaluateAsync<JsonElement>(@"
            () => {
                const cards = document.querySelectorAll('[data-card-context-json]');
                const results = [];
                for (const card of cards) {
                    try {
                        const json = JSON.parse(card.getAttribute('data-card-context-json'));
                        results.push({
                            hasContext: true,
                            keys: Object.keys(json),
                            sessionId: json.sessionId,
                            customerId: json.customerId
                        });
                    } catch(e) {
                        results.push({ error: e.message });
                    }
                }
                return results;
            }
        ");
        Console.WriteLine($"Product data from JS eval: {productData.GetRawText()}");

        // Try to find product titles by looking at h2, h3, or specific text patterns
        var headings = page.Locator("h1, h2, h3, h4, h5, h6");
        var headingCount = await headings.CountAsync();
        Console.WriteLine($"Heading elements: {headingCount}");
        for (int i = 0; i < Math.Min(headingCount, 20); i++)
        {
            var text = await headings.Nth(i).InnerTextAsync();
            if (!string.IsNullOrWhiteSpace(text))
                Console.WriteLine($"  Heading {i}: {text.Substring(0, Math.Min(100, text.Length))}");
        }

        await page.ScreenshotAsync(new PageScreenshotOptions { Path = "wfm-milk-v2.png", FullPage = true });

        await browser.CloseAsync();
    }
}
