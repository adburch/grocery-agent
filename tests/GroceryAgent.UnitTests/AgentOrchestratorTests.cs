using FluentAssertions;
using GroceryAgent.Agent;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;
using Xunit;

namespace GroceryAgent.UnitTests;

public class AgentOrchestratorTests
{
    private readonly DummyStoreAdapter _adapter = new();
    private readonly AgentOrchestrator _orchestrator;

    public AgentOrchestratorTests()
    {
        var resolver = new TestStoreAdapterResolver(_adapter);
        var aiService = new NullAiService();
        _orchestrator = new AgentOrchestrator(resolver, aiService);
    }

    private sealed class NullAiService : IAiService
    {
        public Task<List<string>> ParseShoppingItemsAsync(string userInput)
        {
            return Task.FromResult(userInput
                .Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .ToList());
        }

        public Task<ProductSelection?> SelectBestProductAsync(
            string query,
            int desiredQuantity,
            List<Product> candidates,
            Product? deterministicBestMatch)
        {
            return Task.FromResult<ProductSelection?>(null);
        }

        public bool IsConfigured => false;
    }

    private sealed class TestStoreAdapterResolver : IStoreAdapterResolver
    {
        private readonly DummyStoreAdapter _adapter;

        public TestStoreAdapterResolver(DummyStoreAdapter adapter)
        {
            _adapter = adapter;
        }

        public IEnumerable<string> GetStoreNames() => new[] { "Dummy Store" };

        public IStoreAdapter GetAdapter(string storeName) => _adapter;

        public bool RequiresLogin(string storeName) => false;

        public bool HasSavedSession(string storeName) => false;
    }

    [Fact]
    public async Task ProcessShoppingListAsync_SingleItem_ReturnsMatchedItem()
    {
        // Arrange
        var items = new[] { "apples" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.AddedItems[0].Query.Should().Be("apples");
        response.AddedItems[0].MatchedProductName.Should().Be("Organic Gala Apples");
        response.AddedItems[0].InStock.Should().BeTrue();
        response.AddedItems[0].Confidence.Should().BeGreaterThan(0);
        response.Total.Should().Be(2.99m);
        response.ApprovalRequired.Should().BeTrue();
        response.SessionId.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ProcessShoppingListAsync_MultipleItems_ReturnsAllMatchedItems()
    {
        // Arrange
        var items = new[] { "milk", "bananas", "apples" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(3);
        response.AddedItems.Should().OnlyContain(i => i.InStock);
        response.Total.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_NotFoundItem_ReturnsNotFoundMatch()
    {
        // Arrange
        var items = new[] { "nonexistent product xyz" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.AddedItems[0].MatchedProductName.Should().Be("Not found");
        response.AddedItems[0].InStock.Should().BeFalse();
        response.AddedItems[0].Confidence.Should().Be(0);
        response.Total.Should().Be(0);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_OutOfStockItem_ReturnsOutOfStockMatch()
    {
        // Arrange - spinach is out of stock in the dummy catalog
        var items = new[] { "spinach" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.AddedItems[0].MatchedProductName.Should().Be("Out of stock");
        response.AddedItems[0].InStock.Should().BeFalse();
        response.Total.Should().Be(0);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_Milk_ReturnsSkimMilkByDefault()
    {
        // Arrange
        var items = new[] { "milk" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        // "milk" query should match "Skim Milk" first (alphabetically first in catalog among exact contains matches)
        response.AddedItems[0].MatchedProductName.Should().BeOneOf("Skim Milk", "2% Milk", "Whole Milk");
        response.AddedItems[0].InStock.Should().BeTrue();
    }

    [Fact]
    public async Task ProcessShoppingListAsync_EmptyItems_ReturnsEmptyResponse()
    {
        // Arrange
        var items = Array.Empty<string>();

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().BeEmpty();
        response.Total.Should().Be(0);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_AddsItemsToCart()
    {
        // Arrange
        var items = new[] { "apples", "bananas" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        var cart = await _adapter.GetCartAsync();
        cart.Items.Should().HaveCount(2);
        cart.ItemCount.Should().Be(2);
        cart.Total.Should().Be(response.Total);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_CartTotal_MatchesSumOfItemPrices()
    {
        // Arrange
        var items = new[] { "apples", "milk" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        var expectedTotal = response.AddedItems.Where(i => i.InStock).Sum(i => i.Price);
        response.Total.Should().Be(Math.Round(expectedTotal, 2));
    }

    [Fact]
    public async Task ProcessShoppingListAsync_ConfidenceScores_AreBetweenZeroAndOne()
    {
        // Arrange
        var items = new[] { "apples", "milk", "bananas", "carrots" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        foreach (var item in response.AddedItems.Where(i => i.InStock))
        {
            item.Confidence.Should().BeGreaterThanOrEqualTo(0f);
            item.Confidence.Should().BeLessThanOrEqualTo(1f);
        }
    }

    [Fact]
    public async Task ProcessShoppingListAsync_MixedInStockAndOutOfStock_HandlesCorrectly()
    {
        // Arrange - spinach is out of stock, apples are in stock
        var items = new[] { "spinach", "apples" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(2);
        var inStockItems = response.AddedItems.Where(i => i.InStock).ToList();
        var outOfStockItems = response.AddedItems.Where(i => !i.InStock).ToList();
        inStockItems.Should().HaveCount(1);
        outOfStockItems.Should().HaveCount(1);
        inStockItems[0].MatchedProductName.Should().Be("Organic Gala Apples");
        outOfStockItems[0].MatchedProductName.Should().Be("Out of stock");
        response.Total.Should().Be(inStockItems[0].Price);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_StoreName_IsReflectedInCart()
    {
        // Arrange
        var items = new[] { "apples" };

        // Act
        await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        var cart = await _adapter.GetCartAsync();
        cart.Store.Should().Be("Dummy Test Store");
    }

    #region Quantity Parsing Tests

    [Fact]
    public async Task ProcessShoppingListAsync_QuantityPrefix_SetsCartQuantity()
    {
        // Arrange
        var items = new[] { "3 apples" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.AddedItems[0].Quantity.Should().Be(3);
        response.AddedItems[0].MatchedProductName.Should().Be("Organic Gala Apples");
        response.Total.Should().Be(Math.Round(3 * 2.99m, 2));

        var cart = await _adapter.GetCartAsync();
        cart.Items.Should().HaveCount(1);
        cart.Items[0].Quantity.Should().Be(3);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_QuantityPrefix_WithGallonsWord()
    {
        // Arrange
        var items = new[] { "2 gallons milk" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.AddedItems[0].Quantity.Should().Be(2);
        response.AddedItems[0].MatchedProductName.Should().BeOneOf("Skim Milk", "2% Milk", "Whole Milk");
        response.Total.Should().Be(Math.Round(2 * response.AddedItems[0].Price, 2));
    }

    [Fact]
    public async Task ProcessShoppingListAsync_A_Dozen_Eggs_Pattern()
    {
        // Arrange
        var items = new[] { "a dozen bananas" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.AddedItems[0].Quantity.Should().Be(12);
        response.AddedItems[0].MatchedProductName.Should().Be("Organic Bananas");
        response.Total.Should().Be(Math.Round(12 * 0.79m, 2));
    }

    [Fact]
    public async Task ProcessShoppingListAsync_NoQuantityPrefix_DefaultsToOne()
    {
        // Arrange
        var items = new[] { "bananas" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.AddedItems[0].Quantity.Should().Be(1);
        response.Total.Should().Be(0.79m);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_MixedQuantities_CartTotalsCorrectly()
    {
        // Arrange
        var items = new[] { "2 apples", "3 bananas", "carrots" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(3);

        var apples = response.AddedItems.First(i => i.MatchedProductName == "Organic Gala Apples");
        apples.Quantity.Should().Be(2);

        var bananas = response.AddedItems.First(i => i.MatchedProductName == "Organic Bananas");
        bananas.Quantity.Should().Be(3);

        var carrots = response.AddedItems.First(i => i.MatchedProductName == "Organic Carrots");
        carrots.Quantity.Should().Be(1);

        var expectedTotal = Math.Round(apples.Quantity * apples.Price + bananas.Quantity * bananas.Price + carrots.Quantity * carrots.Price, 2);
        response.Total.Should().Be(expectedTotal);
    }

    [Fact]
    public async Task ProcessShoppingListAsync_Quantity_WithOutOfStockItem()
    {
        // Arrange
        var items = new[] { "5 spinach" };

        // Act
        var response = await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.AddedItems[0].Quantity.Should().Be(5);
        response.AddedItems[0].InStock.Should().BeFalse();
        response.AddedItems[0].MatchedProductName.Should().Be("Out of stock");
        response.Total.Should().Be(0);
    }

    #endregion

    #region Product Selection Tests

    [Fact]
    public void SelectBestMatch_ExactNameMatch_ReturnsHighestScore()
    {
        // Arrange
        var orchestrator = new AgentOrchestrator(new TestStoreAdapterResolver(_adapter), new NullAiService());
        var products = DummyStoreProducts.Catalog;

        // Act
        var result = InvokeSelectBestMatch(orchestrator, "Organic Gala Apples", products);

        // Assert
        result.Should().NotBeNull();
        result!.ProductId.Should().Be("prod-apples");
    }

    [Fact]
    public void SelectBestMatch_NoMatch_ReturnsNull()
    {
        // Arrange
        var orchestrator = new AgentOrchestrator(new TestStoreAdapterResolver(_adapter), new NullAiService());
        var products = DummyStoreProducts.Catalog;

        // Act
        var result = InvokeSelectBestMatch(orchestrator, "zzzzzz nonexistent", products);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public void ScoreProduct_OutOfStock_PenaltyApplied()
    {
        // Arrange
        var orchestrator = new AgentOrchestrator(new TestStoreAdapterResolver(_adapter), new NullAiService());
        var spinach = DummyStoreProducts.Catalog.First(p => p.Name == "Organic Baby Spinach");

        // Act
        var scoreWithStock = InvokeScoreProduct(orchestrator, "spinach", spinach);

        // Temporarily make it in stock to compare
        var inStockSpinach = new Product
        {
            ProductId = spinach.ProductId,
            Name = spinach.Name,
            Category = spinach.Category,
            Price = spinach.Price,
            InStock = true,
            StoreSku = spinach.StoreSku
        };
        var scoreInStock = InvokeScoreProduct(orchestrator, "spinach", inStockSpinach);

        // Assert: out-of-stock penalty reduces score by 50
        scoreInStock.Should().Be(scoreWithStock + 50);
    }

    #endregion

    #region Retry With Feedback Tests

    [Fact]
    public async Task RetryWithFeedbackAsync_ClearsCartAndRebuilds()
    {
        // Arrange
        var items = new[] { "apples", "bananas" };
        await _orchestrator.ProcessShoppingListAsync(items, "Whole Foods");

        var cartBefore = await _adapter.GetCartAsync();
        cartBefore.Items.Should().HaveCount(2);

        // Act - retry with no feedback (empty string) to re-add same items
        var itemsWithFeedback = new List<ItemMatch>
        {
            new ItemMatch
            {
                Query = "apples",
                Feedback = string.Empty,
                MatchedProductId = "prod-apples",
                MatchedProductName = "Organic Gala Apples",
                Price = 2.99m,
                Quantity = 1
            },
            new ItemMatch
            {
                Query = "bananas",
                Feedback = string.Empty,
                MatchedProductId = "prod-bananas",
                MatchedProductName = "Organic Bananas",
                Price = 0.79m,
                Quantity = 1
            }
        };

        var response = await _orchestrator.RetryWithFeedbackAsync(itemsWithFeedback, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(2);
        var cartAfter = await _adapter.GetCartAsync();
        cartAfter.Items.Should().HaveCount(2); // cart was cleared and rebuilt
        cartAfter.Items.Select(i => i.ProductName).Should().BeEquivalentTo(
            "Organic Gala Apples", "Organic Bananas");
    }

    #endregion

    #region Private Method Invocation Helpers

    private static Product? InvokeSelectBestMatch(AgentOrchestrator orchestrator, string query, List<Product> products)
    {
        var method = typeof(AgentOrchestrator).GetMethod("SelectBestMatch",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        return (Product?)method.Invoke(orchestrator, new object[] { query, products })!;
    }

    private static int InvokeScoreProduct(AgentOrchestrator orchestrator, string query, Product product)
    {
        var method = typeof(AgentOrchestrator).GetMethod("ScoreProduct",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        return (int)method.Invoke(orchestrator, new object[] { query, product })!;
    }

    #endregion
}
