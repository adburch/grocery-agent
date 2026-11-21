using GroceryAgent.Contracts;

namespace GroceryAgent.StoreAdapters;

public static class DummyStoreProducts
{
    public const string StoreName = "Dummy Test Store";

    public static readonly List<Product> Catalog = new()
    {
        // Produce (12 items)
        new Product
        {
            ProductId = "prod-apples",
            Name = "Organic Gala Apples",
            Category = "Produce",
            Price = 2.99m,
            InStock = true,
            StoreSku = "WF-PROD-001"
        },
        new Product
        {
            ProductId = "prod-bananas",
            Name = "Organic Bananas",
            Category = "Produce",
            Price = 0.79m,
            InStock = true,
            StoreSku = "WF-PROD-002"
        },
        new Product
        {
            ProductId = "prod-oranges",
            Name = "Navel Oranges",
            Category = "Produce",
            Price = 1.49m,
            InStock = true,
            StoreSku = "WF-PROD-003"
        },
        new Product
        {
            ProductId = "prod-strawberries",
            Name = "Organic Strawberries",
            Category = "Produce",
            Price = 4.99m,
            InStock = true,
            StoreSku = "WF-PROD-004"
        },
        new Product
        {
            ProductId = "prod-blueberries",
            Name = "Organic Blueberries",
            Category = "Produce",
            Price = 5.49m,
            InStock = true,
            StoreSku = "WF-PROD-005"
        },
        new Product
        {
            ProductId = "prod-grapes",
            Name = "Red Seedless Grapes",
            Category = "Produce",
            Price = 3.49m,
            InStock = true,
            StoreSku = "WF-PROD-006"
        },
        new Product
        {
            ProductId = "prod-carrots",
            Name = "Organic Carrots",
            Category = "Produce",
            Price = 1.99m,
            InStock = true,
            StoreSku = "WF-PROD-007"
        },
        new Product
        {
            ProductId = "prod-broccoli",
            Name = "Organic Broccoli Crowns",
            Category = "Produce",
            Price = 2.49m,
            InStock = true,
            StoreSku = "WF-PROD-008"
        },
        new Product
        {
            ProductId = "prod-spinach",
            Name = "Organic Baby Spinach",
            Category = "Produce",
            Price = 3.99m,
            InStock = false, // out of stock to test handling
            StoreSku = "WF-PROD-009"
        },
        new Product
        {
            ProductId = "prod-tomatoes",
            Name = "Vine-Ripe Tomatoes",
            Category = "Produce",
            Price = 3.29m,
            InStock = true,
            StoreSku = "WF-PROD-010"
        },
        new Product
        {
            ProductId = "prod-potatoes",
            Name = "Yukon Gold Potatoes",
            Category = "Produce",
            Price = 1.79m,
            InStock = true,
            StoreSku = "WF-PROD-011"
        },
        new Product
        {
            ProductId = "prod-onions",
            Name = "Yellow Onions",
            Category = "Produce",
            Price = 1.29m,
            InStock = true,
            StoreSku = "WF-PROD-012"
        },

        // Dairy - Milk (3 items)
        new Product
        {
            ProductId = "milk-skim",
            Name = "Skim Milk",
            Category = "Dairy",
            Price = 3.49m,
            InStock = true,
            StoreSku = "WF-DAIRY-001"
        },
        new Product
        {
            ProductId = "milk-2pct",
            Name = "2% Milk",
            Category = "Dairy",
            Price = 3.59m,
            InStock = true,
            StoreSku = "WF-DAIRY-002"
        },
        new Product
        {
            ProductId = "milk-whole",
            Name = "Whole Milk",
            Category = "Dairy",
            Price = 3.69m,
            InStock = true,
            StoreSku = "WF-DAIRY-003"
        }
    };
}
