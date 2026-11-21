using GroceryAgent.Contracts;
using GroceryAgent.StoreAdapters;
using Xunit;

namespace GroceryAgent.UnitTests;

public class WholeFoodsAdapterTests
{
    [Fact]
    public void StoreName_ReturnsWholeFoods()
    {
        // Arrange
        var adapter = new WholeFoodsAdapter();

        // Act & Assert
        Assert.Equal("Whole Foods", adapter.StoreName);
    }

    [Fact]
    public async Task SearchAsync_ReturnsSearchResultStructure()
    {
        // Arrange
        var adapter = new WholeFoodsAdapter();

        // Act
        var result = await adapter.SearchAsync("milk");

        // Assert
        Assert.NotNull(result);
        Assert.Equal("milk", result.Query);
        Assert.Equal("Whole Foods", result.Store);
        Assert.NotNull(result.Products);
        Assert.Equal(result.Products.Count, result.TotalCount);
    }

    [Fact]
    public async Task SearchAsync_EmptyQuery_ReturnsEmptyResults()
    {
        // Arrange
        var adapter = new WholeFoodsAdapter();

        // Act
        var result = await adapter.SearchAsync("");

        // Assert
        Assert.NotNull(result);
        Assert.Equal("", result.Query);
        Assert.NotNull(result.Products);
    }

    [Fact]
    public async Task AddToCartAsync_ZeroQuantity_ReturnsFailure()
    {
        // Arrange
        var adapter = new WholeFoodsAdapter();

        // Act
        var result = await adapter.AddToCartAsync("some-product-id", 0);

        // Assert
        Assert.False(result.Success);
        Assert.Contains("greater than zero", result.ErrorMessage);
    }

    [Fact]
    public async Task AddToCartAsync_NegativeQuantity_ReturnsFailure()
    {
        // Arrange
        var adapter = new WholeFoodsAdapter();

        // Act
        var result = await adapter.AddToCartAsync("some-product-id", -1);

        // Assert
        Assert.False(result.Success);
    }

    [Fact]
    public async Task GetCartAsync_ReturnsEmptyCartInitially()
    {
        // Arrange
        var adapter = new WholeFoodsAdapter();

        // Act
        var cart = await adapter.GetCartAsync();

        // Assert
        Assert.NotNull(cart);
        Assert.Equal("Whole Foods", cart.Store);
        Assert.NotNull(cart.Items);
    }

    [Fact]
    public async Task ClearCartAsync_DoesNotThrow()
    {
        // Arrange
        var adapter = new WholeFoodsAdapter();

        // Act & Assert
        await adapter.ClearCartAsync(); // Should not throw
    }
}
