# Personal Grocery Agent
## Architecture Plan (C# + NVIDIA NIM + Playwright)

Version: 1.1

---

# Goal

Build a personal grocery assistant that can:

- Accept natural language shopping requests
- Plan meals
- Generate shopping lists
- Remember preferences
- Search grocery stores
- Fill carts automatically
- Suggest substitutions
- Require human approval before checkout
- Place grocery orders after approval

Primary interface:

- **Native WPF desktop app** (replaced Blazor Server web app for prototype)
- Single user (personal use only)

---

# High-Level Architecture

```text
┌────────────────────┐
│   WPF Desktop UI   │
└─────────┬──────────┘
          │
          ▼
┌────────────────────┐
│ Agent Orchestrator │
└─────────┬──────────┘
          │
  ┌───────┼─────────┐
  │       │         │
  ▼       ▼         ▼
Memory  NVIDIA NIM  Store Adapters
                     │
                     ▼

           API Stores / Playwright
                     │
                     ▼

              Online Retailers
```

---

# Technology Stack

## Frontend

- **WPF (Windows Presentation Foundation)** with native XAML
- Target framework: .NET 11

Reasons:

- Local desktop app (no browser dependency)
- Native Windows look and feel
- Faster startup than Blazor WebView (avoided WebView2 SDK dependency issues)
- All C#
- High AI coding productivity

Note: Blazor WebView was evaluated but rejected due to `Microsoft.Windows.SDK.NET` dependency not being available in the development environment.

---

## Backend

- Shared C# class libraries (no separate ASP.NET Core API for prototype)
- Dependency Injection via Microsoft.Extensions.DependencyInjection
- Logging via Serilog
- Target framework: .NET 11

Features:

- Dependency Injection
- Logging
- Background jobs (planned)

---

## AI Layer

NVIDIA NIM API

Responsibilities:

- Understand user intent
- Generate meal plans
- Build shopping lists
- Suggest substitutions
- Evaluate budgets

The LLM never directly manipulates browsers.

NuGet: `Microsoft.SemanticKernel`

---

## Browser Automation

Microsoft Playwright

Responsibilities:

- Authenticate websites
- Search products
- Add items to cart
- Capture pricing
- Complete checkout

NuGet: `Microsoft.Playwright`

---

## Database

SQLite (initially)

Later:

- PostgreSQL

Stores:

- Preferences
- Purchase history
- Store credentials
- Pantry inventory
- Agent memory

NuGet: `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Design`

---

# Solution Structure

```text
GroceryAgent.sln

src/

├── GroceryAgent.Web          ← Blazor Server (kept for reference, not used in prototype)
├── GroceryAgent.Api          ← ASP.NET Core API (planned, not implemented)
├── GroceryAgent.Desktop      ← WPF desktop app (primary UI for prototype)
├── GroceryAgent.Agent        ← AgentOrchestrator, ShoppingListService
├── GroceryAgent.StoreAdapters ← DummyStoreAdapter, WholeFoodsAdapter, GiantEagleAdapter
├── GroceryAgent.Playwright   ← Placeholder for Playwright-specific code
├── GroceryAgent.Data         ← Placeholder for data access layer
└── GroceryAgent.Contracts    ← Shared DTOs: ShoppingModels, StoreModels, IStoreAdapter

tests/

├── GroceryAgent.UnitTests    ← 64 unit tests passing
├── GroceryAgent.IntegrationTests
└── GroceryAgent.PlaywrightTests
```

---

# Core Components

## 1. Agent Orchestrator (`GroceryAgent.Agent`)

Responsibilities:

- Manage workflow
- Call NVIDIA NIM for intent parsing (planned)
- Call store adapters
- Maintain state during shopping session
- Score and select best product matches

Flow:

1. Parse natural language shopping list into individual items
2. Search each item via the selected store adapter
3. Score and select the best matching product (exact name > starts with > contains > category > ID match, in-stock bonus)
4. Add selected items to cart via the adapter
5. Return matched items and cart summary for user approval

Example:

User says:

> Order groceries for tacos this week.

Flow:

1. Parse list: ["ground beef", "taco shells", "lettuce", "cheese", "salsa"]
2. Search store for each item
3. Select best match for each
4. Add to cart
5. Request approval before checkout

---

## 2. Memory Service

Tracks:

- Favorite brands
- Allergy information
- Budget limits
- Store preferences
- Purchase history

Example:

```json
{
  "favoriteMilk": "Fairlife",
  "favoriteEggs": "Eggland's Best",
  "weeklyBudget": 150
}
```

---

## 3. Store Adapter Layer (`GroceryAgent.Contracts` + `GroceryAgent.StoreAdapters`)

Interface:

```csharp
public interface IStoreAdapter
{
    string StoreName { get; }

    Task<SearchResult> SearchAsync(string query);

    Task<CartResult> AddToCartAsync(string productId, int quantity);

    Task<CartSummary> GetCartAsync();

    Task ClearCartAsync();
}
```

Implementations:

```text
DummyStoreAdapter      ← Test double with 15 produce + 3 milk items (no login required)
WholeFoodsAdapter      ← Playwright-based, searches wholefoodsmarket.com (login required for add-to-cart)
GiantEagleAdapter      ← Playwright-based, searches gianteagle.com (login required for add-to-cart)
WalmartAdapter         ← Planned
TargetAdapter          ← Planned
CostcoAdapter          ← Planned
InstacartAdapter       ← Planned
```

### Store Models (`GroceryAgent.Contracts/StoreModels.cs`)

- `Product` — ProductId, Name, Category, Price, InStock, ImageUrl, StoreSku
- `SearchResult` — Query, Store, Products, TotalCount
- `CartItem` — ProductId, ProductName, Quantity, UnitPrice, LineTotal
- `CartSummary` — Store, Items, Total, ItemCount
- `CartResult` — Success, ProductId, Quantity, ErrorMessage, Cart

### Shopping Models (`GroceryAgent.Contracts/ShoppingModels.cs`)

- `ShoppingListRequest` — Items[], Store
- `ItemMatch` — Query, MatchedProductId, MatchedProductName, Price, Confidence, InStock
- `CartResponse` — AddedItems[], Total, ApprovalRequired, SessionId

---

## 4. Playwright Adapter

Used when no store API exists. Both WholeFoodsAdapter and GiantEagleAdapter use Playwright.

Responsibilities:

- Launch browser (Chromium, headless)
- Navigate to store search pages
- Dismiss cookie consent dialogs
- Select a store (to enable pricing)
- Search products
- Add to cart
- Capture cart summary

### Key Findings (Prototype Testing)

| Store | Search URL | Search Without Login | Add-to-Cart Without Login | Notes |
|-------|-----------|---------------------|--------------------------|-------|
| Whole Foods | `https://www.wholefoodsmarket.com/alm/storefront?almBrandId=...&text={q}` | ✅ Yes | ❌ No (login required) | Direct product pages return 403 |
| Giant Eagle | `https://www.gianteagle.com/grocery/search?q={q}` | ✅ Yes | ❌ No (login required) | Cookie consent must be dismissed |
| Dummy Store | N/A (in-memory) | ✅ Yes | ✅ Yes | Test double with 18 products |

This means the prototype can search and display products without credentials, but cannot complete the add-to-cart flow against real stores without store login credentials.

---

# Security

## Secrets

Store:

- NVIDIA NIM API Keys
- Retail credentials (Whole Foods, Giant Eagle, etc.)

Use:

```text
dotnet user-secrets
```

Development only.

Production:

```text
Environment variables
```

---

## Human Approval Gate

Never allow:

```text
LLM → Checkout
```

Always require:

```text
LLM
  ↓
Populate Cart
  ↓
User Approval
  ↓
Checkout
```

The desktop UI displays matched items with prices and requires explicit "Approve" before proceeding. No checkout occurs without user confirmation.

---

# Required Software

## .NET SDK

Download:

https://dotnet.microsoft.com/download

Recommended:

.NET 11 SDK (released November 10, 2026)

Verify:

```bash
dotnet --version
```

Current: 11.0.100

---

## Visual Studio

Recommended:

Visual Studio 2025 Community

Workloads:

- .NET Desktop Development (WPF)
- ASP.NET Development (for API, planned)

Alternative:

VS Code

---

## Git

Download:

https://git-scm.com/downloads

Verify:

```bash
git --version
```

---

## Playwright

Install package:

```bash
dotnet add package Microsoft.Playwright
```

Install browser binaries:

```bash
playwright install chromium
```

---

## SQLite

Optional tool:

https://sqlitebrowser.org

Useful for inspection.

---

# NuGet Packages

## AI

```bash
dotnet add package Microsoft.SemanticKernel
```

Project: `GroceryAgent.Agent`

---

## Playwright

```bash
dotnet add package Microsoft.Playwright
```

Projects: `GroceryAgent.StoreAdapters`, `GroceryAgent.PlaywrightTests`

---

## Database

```bash
dotnet add package Microsoft.EntityFrameworkCore.Sqlite --version 9.0.0

dotnet add package Microsoft.EntityFrameworkCore.Design --version 9.0.0
```

Project: `GroceryAgent.Data`

Note: Version 9.0.0 used for .NET 11 compatibility (v11 requires .NET 11+ but EF Core 11 packages target net11.0).

---

## Logging

```bash
dotnet add package Serilog.AspNetCore
```

Projects: `GroceryAgent.Web`, `GroceryAgent.Api`, `GroceryAgent.Desktop`

---

## Validation

```bash
dotnet add package FluentValidation
```

Project: `GroceryAgent.Api`

---

## UI Frameworks

```bash
dotnet add package MudBlazor --version 9.14.0
```

Project: `GroceryAgent.Web` (reference only)

WPF is built-in with .NET 11 Windows SDK.

---

## Testing

```bash
dotnet add package xunit

dotnet add package FluentAssertions

dotnet add package coverlet.collector
```

Projects: All test projects

---

# Initial Development Plan

## Phase 1 (Complete)

Goal: Shopping List Builder

Features:

- ✅ Desktop WPF UI with shopping list input
- ✅ Agent orchestrator with search → match → add-to-cart flow
- ✅ DummyStoreAdapter for testing without credentials
- ✅ Human approval gate (Approve/Reject)
- ✅ Cart total displayed before approval
- ✅ 64 unit tests passing
- ✅ Solution builds with 0 errors on .NET 11

## Phase 2 (Planned)

Goal: Store Search

Features:

- Product lookup with real store adapters (Whole Foods, Giant Eagle)
- Price comparison across stores
- Store login credential management

## Phase 3 (Planned)

Goal: Cart Automation

Features:

- Add items with credentials
- Manage quantities
- Substitutions when out of stock

## Phase 4 (Planned)

Goal: Approval Workflow

Features:

- Cart review UI (implemented in prototype)
- Cost summary (implemented in prototype)
- Checkout approval (implemented in prototype)

## Phase 5 (Planned)

Goal: Full Household Assistant

Features:

- Pantry tracking
- Weekly meal planning
- Budget optimization
- Coupon discovery
- SQLite data layer
- NVIDIA NIM integration
- ASP.NET Core API endpoint

---

# Current Status

## What Works

- Desktop WPF app launches and displays shopping list UI
- User enters natural language items (one per line)
- User selects a store (Whole Foods pre-selected)
- Agent searches DummyStoreAdapter and returns matched items with prices
- Cart total calculated and displayed
- User can Approve or Reject the cart
- All 64 unit tests pass
- Solution builds with 0 errors on .NET 11

## What Needs Credentials

- WholeFoodsAdapter search works, but add-to-cart requires Whole Foods/Amazon login
- GiantEagleAdapter search works, but add-to-cart requires Giant Eagle login
- Direct product detail pages return 403 on Whole Foods without login

## What Is Planned But Not Built

- ASP.NET Core API (`GroceryAgent.Api`)
- NVIDIA NIM integration (`Microsoft.SemanticKernel`)
- SQLite data layer (`GroceryAgent.Data`)
- Real store add-to-cart (requires credentials)
- User-secrets for API keys and store credentials
- Integration tests (`GroceryAgent.IntegrationTests`)
- Playwright UI tests (`GroceryAgent.PlaywrightTests`)

---

# Future Enhancements

- Voice interface
- Mobile app (.NET MAUI for iOS/Android)
- Receipt processing
- Nutrition tracking
- Family accounts
- Inventory recognition via photos
- Home Assistant integration