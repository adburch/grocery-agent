using FluentAssertions;
using GroceryAgent.Agent;
using GroceryAgent.Contracts;
using Xunit;

namespace GroceryAgent.UnitTests;

public class ShoppingListServiceTests
{
    private readonly ShoppingListService _service = new();

    [Fact]
    public void ParseItems_WithValidInput_ReturnsTrimmedItems()
    {
        // Arrange
        var input = "milk\neggs\n  bananas  \n\nbread";

        // Act
        var result = _service.ParseItems(input);

        // Assert
        result.Should().HaveCount(4);
        result.Should().Contain("milk");
        result.Should().Contain("eggs");
        result.Should().Contain("bananas");
        result.Should().Contain("bread");
    }

    [Fact]
    public void ParseItems_WithEmptyString_ReturnsEmptyArray()
    {
        // Arrange
        var input = "";

        // Act
        var result = _service.ParseItems(input);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void ParseItems_WithWhitespaceOnly_ReturnsEmptyArray()
    {
        // Arrange
        var input = "   \n  \n   ";

        // Act
        var result = _service.ParseItems(input);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void ParseItems_WithNull_ReturnsEmptyArray()
    {
        // Arrange
        string? input = null;

        // Act
        var result = _service.ParseItems(input);

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public void ParseItems_WithSingleItem_ReturnsSingleItemArray()
    {
        // Arrange
        var input = "milk";

        // Act
        var result = _service.ParseItems(input);

        // Assert
        result.Should().HaveCount(1);
        result[0].Should().Be("milk");
    }

    [Fact]
    public void BuildMockResponse_ReturnsOneMatchPerItem()
    {
        // Arrange
        var items = new[] { "milk", "eggs" };

        // Act
        var response = _service.BuildMockResponse(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().HaveCount(2);
        response.AddedItems.Should().OnlyContain(i => i.InStock == true || i.InStock == false);
    }

    [Fact]
    public void BuildMockResponse_MatchedProductName_ContainsStoreAndQuery()
    {
        // Arrange
        var items = new[] { "Milk" };

        // Act
        var response = _service.BuildMockResponse(items, "Whole Foods");

        // Assert
        var item = response.AddedItems.First();
        item.Query.Should().Be("Milk");
        item.MatchedProductName.Should().Contain("Whole Foods");
        item.MatchedProductName.Should().Contain("milk");
    }

    [Fact]
    public void BuildMockResponse_Total_EqualsSumOfInStockItemPrices()
    {
        // Arrange - use a fixed seed scenario is hard with Random, so verify total >= 0 and <= sum of all prices
        var items = new[] { "item1", "item2", "item3" };

        // Act
        var response = _service.BuildMockResponse(items, "Whole Foods");

        // Assert
        var expectedTotal = response.AddedItems.Where(i => i.InStock).Sum(i => i.Price);
        response.Total.Should().Be(Math.Round(expectedTotal, 2));
    }

    [Fact]
    public void BuildMockResponse_Confidence_IsBetween0_75And1_0()
    {
        // Arrange
        var items = new[] { "item1", "item2", "item3", "item4", "item5" };

        // Act
        var response = _service.BuildMockResponse(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().OnlyContain(i => i.Confidence >= 0.75f && i.Confidence <= 1.0f);
    }

    [Fact]
    public void BuildMockResponse_ApprovalRequired_IsTrue()
    {
        // Arrange
        var items = new[] { "milk" };

        // Act
        var response = _service.BuildMockResponse(items, "Whole Foods");

        // Assert
        response.ApprovalRequired.Should().BeTrue();
    }

    [Fact]
    public void BuildMockResponse_SessionId_IsNotEmpty()
    {
        // Arrange
        var items = new[] { "milk" };

        // Act
        var response = _service.BuildMockResponse(items, "Whole Foods");

        // Assert
        response.SessionId.Should().NotBeNullOrWhiteSpace();
        response.SessionId.Should().HaveLength(12);
    }

    [Fact]
    public void BuildMockResponse_WithEmptyItems_ReturnsEmptyAddedItemsAndZeroTotal()
    {
        // Arrange
        var items = Array.Empty<string>();

        // Act
        var response = _service.BuildMockResponse(items, "Whole Foods");

        // Assert
        response.AddedItems.Should().BeEmpty();
        response.Total.Should().Be(0);
    }

    [Fact]
    public void CreateRequest_ReturnsShoppingListRequest_WithItemsAndStore()
    {
        // Arrange
        var items = new[] { "milk", "eggs" };
        var store = "Whole Foods";

        // Act
        var request = _service.CreateRequest(items, store);

        // Assert
        request.Items.Should().BeEquivalentTo(items);
        request.Store.Should().Be(store);
    }
}
