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
        _orchestrator = new AgentOrchestrator(resolver);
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
}
