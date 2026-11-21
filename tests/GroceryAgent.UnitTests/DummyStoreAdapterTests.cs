using FluentAssertions;
using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;
using Xunit;

namespace GroceryAgent.UnitTests;

public class DummyStoreAdapterTests
{
    private readonly DummyStoreAdapter _adapter = new();

    [Fact]
    public void StoreName_ReturnsDummyTestStore()
    {
        // Act & Assert
        _adapter.StoreName.Should().Be("Dummy Test Store");
    }

    [Fact]
    public async Task SearchAsync_ByProduceName_ReturnsMatchingProducts()
    {
        // Act
        var result = await _adapter.SearchAsync("apples");

        // Assert
        result.Query.Should().Be("apples");
        result.Store.Should().Be("Dummy Test Store");
        result.Products.Should().HaveCount(1);
        result.Products[0].Name.Should().Be("Organic Gala Apples");
        result.Products[0].Category.Should().Be("Produce");
        result.Products[0].Price.Should().Be(2.99m);
        result.Products[0].InStock.Should().BeTrue();
    }

    [Fact]
    public async Task SearchAsync_ByCategory_ReturnsAllCategoryProducts()
    {
        // Act
        var result = await _adapter.SearchAsync("Produce");

        // Assert
        result.Products.Should().HaveCount(12);
        result.Products.Should().OnlyContain(p => p.Category == "Produce");
        result.TotalCount.Should().Be(12);
    }

    [Fact]
    public async Task SearchAsync_ByMilk_ReturnsThreeMilkProducts()
    {
        // Act
        var result = await _adapter.SearchAsync("Milk");

        // Assert
        result.Products.Should().HaveCount(3);
        result.Products.Should().Contain(p => p.Name == "Skim Milk");
        result.Products.Should().Contain(p => p.Name == "2% Milk");
        result.Products.Should().Contain(p => p.Name == "Whole Milk");
        result.Products.Should().OnlyContain(p => p.Category == "Dairy");
    }

    [Fact]
    public async Task SearchAsync_PartialMatch_ReturnsMatchingProducts()
    {
        // Act
        var result = await _adapter.SearchAsync("banana");

        // Assert
        result.Products.Should().HaveCount(1);
        result.Products[0].Name.Should().Be("Organic Bananas");
    }

    [Fact]
    public async Task SearchAsync_NoMatch_ReturnsEmptyResults()
    {
        // Act
        var result = await _adapter.SearchAsync("nonexistent item xyz");

        // Assert
        result.Products.Should().BeEmpty();
        result.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task SearchAsync_EmptyQuery_ReturnsEmptyResults()
    {
        // Act
        var result = await _adapter.SearchAsync("");

        // Assert
        result.Products.Should().BeEmpty();
        result.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task SearchAsync_IsCaseInsensitive()
    {
        // Act
        var lower = await _adapter.SearchAsync("apples");
        var upper = await _adapter.SearchAsync("APPLES");
        var mixed = await _adapter.SearchAsync("ApPlEs");

        // Assert
        lower.Products.Should().HaveCount(1);
        upper.Products.Should().HaveCount(1);
        mixed.Products.Should().HaveCount(1);
    }

    [Fact]
    public async Task AddToCartAsync_ValidProduct_AddsToCart()
    {
        // Act
        var result = await _adapter.AddToCartAsync("prod-apples", 2);

        // Assert
        result.Success.Should().BeTrue();
        result.ProductId.Should().Be("prod-apples");
        result.Quantity.Should().Be(2);
        result.ErrorMessage.Should().BeNull();

        var cart = await _adapter.GetCartAsync();
        cart.Items.Should().HaveCount(1);
        cart.Items[0].ProductName.Should().Be("Organic Gala Apples");
        cart.Items[0].Quantity.Should().Be(2);
        cart.Items[0].UnitPrice.Should().Be(2.99m);
        cart.Items[0].LineTotal.Should().Be(5.98m);
        cart.Total.Should().Be(5.98m);
        cart.ItemCount.Should().Be(2);
    }

    [Fact]
    public async Task AddToCartAsync_OutOfStockProduct_Fails()
    {
        // Act - spinach is out of stock in the dummy catalog
        var result = await _adapter.AddToCartAsync("prod-spinach", 1);

        // Assert
        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("out of stock");

        var cart = await _adapter.GetCartAsync();
        cart.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task AddToCartAsync_InvalidProduct_Fails()
    {
        // Act
        var result = await _adapter.AddToCartAsync("invalid-product-id", 1);

        // Assert
        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("not found");

        var cart = await _adapter.GetCartAsync();
        cart.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task AddToCartAsync_ZeroQuantity_Fails()
    {
        // Act
        var result = await _adapter.AddToCartAsync("prod-apples", 0);

        // Assert
        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("greater than zero");
    }

    [Fact]
    public async Task AddToCartAsync_NegativeQuantity_Fails()
    {
        // Act
        var result = await _adapter.AddToCartAsync("prod-apples", -1);

        // Assert
        result.Success.Should().BeFalse();
    }

    [Fact]
    public async Task AddToCartAsync_SameProductTwice_IncrementsQuantity()
    {
        // Act
        await _adapter.AddToCartAsync("prod-apples", 1);
        await _adapter.AddToCartAsync("prod-apples", 3);

        // Assert
        var cart = await _adapter.GetCartAsync();
        cart.Items.Should().HaveCount(1);
        cart.Items[0].Quantity.Should().Be(4);
        cart.Items[0].LineTotal.Should().Be(4 * 2.99m);
        cart.Total.Should().Be(11.96m);
    }

    [Fact]
    public async Task AddToCartAsync_MultipleDifferentProducts_CalculatesCorrectTotal()
    {
        // Act
        await _adapter.AddToCartAsync("prod-apples", 2);    // 2 * 2.99 = 5.98
        await _adapter.AddToCartAsync("milk-whole", 1);    // 1 * 3.69 = 3.69
        await _adapter.AddToCartAsync("prod-bananas", 5);  // 5 * 0.79 = 3.95

        // Assert
        var cart = await _adapter.GetCartAsync();
        cart.Items.Should().HaveCount(3);
        cart.ItemCount.Should().Be(8);
        cart.Total.Should().Be(5.98m + 3.69m + 3.95m);
    }

    [Fact]
    public async Task ClearCartAsync_RemovesAllItems()
    {
        // Arrange
        await _adapter.AddToCartAsync("prod-apples", 2);
        await _adapter.AddToCartAsync("milk-2pct", 1);
        (await _adapter.GetCartAsync()).Items.Should().HaveCount(2);

        // Act
        await _adapter.ClearCartAsync();

        // Assert
        var cart = await _adapter.GetCartAsync();
        cart.Items.Should().BeEmpty();
        cart.Total.Should().Be(0);
        cart.ItemCount.Should().Be(0);
    }

    [Fact]
    public async Task GetCartAsync_EmptyCart_ReturnsZeroTotal()
    {
        // Act
        var cart = await _adapter.GetCartAsync();

        // Assert
        cart.Items.Should().BeEmpty();
        cart.Total.Should().Be(0);
        cart.ItemCount.Should().Be(0);
        cart.Store.Should().Be("Dummy Test Store");
    }

    [Fact]
    public async Task Catalog_HasExactlyFifteenProducts()
    {
        // Act
        var produce = await _adapter.SearchAsync("Produce");
        var dairy = await _adapter.SearchAsync("Dairy");

        // Assert
        produce.Products.Should().HaveCount(12);
        dairy.Products.Should().HaveCount(3);
    }

    [Fact]
    public async Task MilkProducts_HaveCorrectTypesAndPrices()
    {
        // Act
        var result = await _adapter.SearchAsync("Milk");

        // Assert
        var skim = result.Products.First(p => p.Name == "Skim Milk");
        var twoPct = result.Products.First(p => p.Name == "2% Milk");
        var whole = result.Products.First(p => p.Name == "Whole Milk");

        skim.Price.Should().Be(3.49m);
        twoPct.Price.Should().Be(3.59m);
        whole.Price.Should().Be(3.69m);
        skim.InStock.Should().BeTrue();
        twoPct.InStock.Should().BeTrue();
        whole.InStock.Should().BeTrue();
    }
}
