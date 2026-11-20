using FluentAssertions;
using GroceryAgent.Contracts;
using Xunit;

namespace GroceryAgent.UnitTests;

public class ShoppingModelsTests
{
    [Fact]
    public void ShoppingListRequest_CanBeCreated_WithItemsAndStore()
    {
        // Arrange & Act
        var request = new ShoppingListRequest
        {
            Items = ["milk", "eggs", "bananas"],
            Store = "Whole Foods"
        };

        // Assert
        request.Items.Should().HaveCount(3);
        request.Items.Should().Contain("milk");
        request.Items.Should().Contain("eggs");
        request.Items.Should().Contain("bananas");
        request.Store.Should().Be("Whole Foods");
    }

    [Fact]
    public void ShoppingListRequest_DefaultItems_IsEmptyArray()
    {
        // Arrange & Act
        var request = new ShoppingListRequest();

        // Assert
        request.Items.Should().NotBeNull();
        request.Items.Should().BeEmpty();
        request.Store.Should().Be(string.Empty);
    }

    [Fact]
    public void ItemMatch_CanBeCreated_WithAllProperties()
    {
        // Arrange & Act
        var item = new ItemMatch
        {
            Query = "milk",
            MatchedProductId = "wf-abc123",
            MatchedProductName = "Whole Foods milk",
            Price = 4.99m,
            Confidence = 0.95f,
            InStock = true
        };

        // Assert
        item.Query.Should().Be("milk");
        item.MatchedProductId.Should().Be("wf-abc123");
        item.MatchedProductName.Should().Be("Whole Foods milk");
        item.Price.Should().Be(4.99m);
        item.Confidence.Should().Be(0.95f);
        item.InStock.Should().BeTrue();
    }

    [Fact]
    public void ItemMatch_DefaultInStock_IsTrue()
    {
        // Arrange & Act
        var item = new ItemMatch();

        // Assert
        item.InStock.Should().BeTrue();
    }

    [Fact]
    public void CartResponse_CanBeCreated_WithItemsAndTotal()
    {
        // Arrange & Act
        var response = new CartResponse
        {
            AddedItems = new List<ItemMatch>
            {
                new() { Query = "milk", MatchedProductName = "Whole Foods milk", Price = 4.99m, InStock = true }
            },
            Total = 4.99m,
            ApprovalRequired = true,
            SessionId = "abc123"
        };

        // Assert
        response.AddedItems.Should().HaveCount(1);
        response.Total.Should().Be(4.99m);
        response.ApprovalRequired.Should().BeTrue();
        response.SessionId.Should().Be("abc123");
    }

    [Fact]
    public void CartResponse_DefaultAddedItems_IsEmptyList()
    {
        // Arrange & Act
        var response = new CartResponse();

        // Assert
        response.AddedItems.Should().NotBeNull();
        response.AddedItems.Should().BeEmpty();
        response.Total.Should().Be(0);
        response.ApprovalRequired.Should().BeTrue();
        response.SessionId.Should().Be(string.Empty);
    }
}
