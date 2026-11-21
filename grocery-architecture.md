# Personal Grocery Agent
## Architecture Plan (C# + NVIDIA NIM + Playwright)

Version: 1.2

---

# Goal

Build a personal grocery assistant that can:

- Accept natural language shopping requests
- Plan meals
- Generate shopping lists
- Remember preferences
- Search grocery stores
- Fill carts automatically (cart only — **no checkout**)
- Suggest substitutions
- Require human approval before proceeding
- **Never place an order** — the app stops at the cart; checkout is out of scope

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
│ Agent Orchestrator │◄── IAiService (NVIDIA NIM) — product selection + intent
└─────────┬──────────┘
          │
  ┌───────┼─────────┐
  │       │         │
  ▼       ▼         ▼
Memory  NVIDIA NIM  Store Adapters + Auth
                     │
                     ▼

           Playwright Browser (session state only)
                     │
                     ▼

              Online Retailers
```

### Security Boundary (critical)

The **AI model never sees credentials, passwords, tokens, or storage-state files.**

```text
AI Layer (NVIDIA NIM via Semantic Kernel)
  • Sees only: item queries, product names, prices, stock status, user feedback text
  • Never sees: usernames, passwords, API keys, cookies, session tokens

Store Adapter Layer (Playwright)
  • Handles: login, session cookies, storage state, add-to-cart
  • Never sends: credentials to the AI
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

NVIDIA NIM API via Microsoft.SemanticKernel

Responsibilities:

- Parse natural language shopping lists into individual items (`ParseShoppingItemsAsync`)
- Select the best product match from store search results (`SelectBestProductAsync`)
- Validate quantity reasonableness (e.g., reject 50 gallons of milk)
- Receive user feedback text for retries

The LLM never directly manipulates browsers. It receives only sanitized product data — names, prices, stock status. It never receives credentials, cookies, or session tokens.

NuGet: `Microsoft.SemanticKernel`, `Microsoft.SemanticKernel.Connectors.OpenAI`

---

## Browser Automation

Microsoft Playwright

Responsibilities:

- Authenticate websites (one-time manual login, session persisted)
- Search products
- Add items to cart (**checkout is not implemented**)
- Capture cart summary
- Persist/reuse browser session state (cookies + localStorage) via `StorageStateHelper`

NuGet: `Microsoft.Playwright`

---

## Database

SQLite (initially)

Later:

- PostgreSQL

Stores:

- Preferences
- Purchase history
- Pantry inventory
- Agent memory

**Store credentials are NOT stored in the database.** They are kept in user-secrets (dev) or environment variables (prod). Session state is stored as Playwright `storageState` JSON files in `auth/`, never committed.

NuGet: `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Design`

---

# Solution Structure

```text
GroceryAgent.sln

src/

├── GroceryAgent.Web          ← Blazor Server (reference, not used in prototype)
├── GroceryAgent.Api          ← ASP.NET Core API (planned, not implemented)
├── GroceryAgent.Desktop      ← WPF desktop app (primary UI for prototype)
│   ├── App.xaml.cs           ← DI wiring, user-secrets binding for StoreCredentials + NimSettings
│   ├── MainWindow.xaml(.cs)  ← Store dropdown, feedback textboxes, retry button
│   ├── LoginWindow.xaml(.cs) ← One-time store login dialog
│   ├── IStoreAdapterResolver.cs ← Resolves adapters by name, checks saved sessions
│   └── StoreAdapterResolver.cs  ← Desktop implementation of IStoreAdapterResolver
├── GroceryAgent.Agent        ← AgentOrchestrator, ShoppingListService, NimAiService
│   ├── AgentOrchestrator.cs  ← Uses resolver + AI for product selection, RetryWithFeedbackAsync
│   └── NimAiService.cs       ← NVIDIA NIM + Semantic Kernel implementation of IAiService
├── GroceryAgent.StoreAdapters ← DummyStoreAdapter, WholeFoodsAdapter, GiantEagleAdapter
│   ├── Auth/StorageStateHelper.cs ← Save/load Playwright storageState session files
│   └── WholeFoodsAdapter.cs / GiantEagleAdapter.cs ← RequiresLogin, LoginAsync, LoginWithCredentialsAsync
├── GroceryAgent.Playwright   ← Placeholder for Playwright-specific code
├── GroceryAgent.Data         ← Placeholder for data access layer
└── GroceryAgent.Contracts    ← Shared DTOs + interfaces
    ├── IStoreAdapter.cs          ← StoreName, RequiresLogin, LoginAsync, SearchAsync, AddToCartAsync, ...
    ├── IStoreAdapterResolver.cs  ← GetStoreNames, GetAdapter, RequiresLogin, HasSavedSession
    ├── IAiService.cs             ← ParseShoppingItemsAsync, SelectBestProductAsync, IsConfigured
    ├── NimSettings.cs            ← NVIDIA NIM ApiKey, BaseUrl, Model
    ├── StoreCredentials.cs       ← Store login credentials + StorageStatePath per store
    ├── ShoppingModels.cs         ← ItemMatch (with Quantity, Feedback), ProductSelection, CartResponse
    └── StoreModels.cs            ← Product, SearchResult, CartItem, CartSummary, CartResult

tests/

├── GroceryAgent.UnitTests    ← 64 unit tests passing
├── GroceryAgent.IntegrationTests
└── GroceryAgent.PlaywrightTests
```

---

# Core Components

## 1. Agent Orchestrator (`GroceryAgent.Agent`)

Responsibilities:

- Manage shopping workflow
- Call NVIDIA NIM (via `IAiService`) for intent parsing and product selection
- Call store adapters via `IStoreAdapterResolver`
- Maintain state during shopping session
- Support retry with user feedback on individual items

Flow:

1. Parse natural language shopping list into individual items (via `IAiService` or fallback line-splitting)
2. For each item: search the store via the adapter
3. Get deterministic best match from scoring algorithm (passed to AI as context/hint)
4. AI selects the best product and validates quantity (`SelectBestProductAsync`)
5. Fall back to deterministic match if AI is unavailable
6. Add selected items to cart with AI-validated quantity
7. Return matched items and cart summary for user approval
8. On "Retry with Feedback": clear cart, re-search each item with feedback appended to query

Example:

User says:

> Order groceries for tacos this week.

Flow:

1. Parse list: ["ground beef", "taco shells", "lettuce", "cheese", "salsa"]
2. Search store for each item
3. AI selects best match for each (with deterministic scoring as input)
4. AI validates quantity (e.g., 1 lb ground beef, not 10)
5. Add to cart
6. User reviews matched items, can add feedback per item, then Approve or Reject All

---

## 2. AI Service (`IAiService`)

Interface:

```csharp
public interface IAiService
{
    Task<List<string>> ParseShoppingItemsAsync(string userInput);
    Task<ProductSelection?> SelectBestProductAsync(
        string query, int desiredQuantity, List<Product> candidates, Product? deterministicBestMatch);
    bool IsConfigured { get; }
}
```

Implementation: `NimAiService` — NVIDIA NIM via Semantic Kernel, OpenAI-compatible endpoint.

Falls back to simple line-splitting and deterministic scoring when not configured.

`ProductSelection` — ProductId, ProductName, Quantity, Reasoning, IsAiSelected.

---

## 3. Store Adapter Layer (`GroceryAgent.Contracts` + `GroceryAgent.StoreAdapters`)

Interface:

```csharp
public interface IStoreAdapter
{
    string StoreName { get; }
    bool RequiresLogin { get; }
    Task LoginAsync();
    Task LoginWithCredentialsAsync(string username, string password);
    Task<SearchResult> SearchAsync(string query);
    Task<CartResult> AddToCartAsync(string productId, int quantity);
    Task<CartSummary> GetCartAsync();
    Task ClearCartAsync();
}
```

Implementations:

```text
DummyStoreAdapter      ← Test double with in-memory catalog (no login required)
WholeFoodsAdapter      ← Playwright-based, searches wholefoodsmarket.com (login required for add-to-cart)
GiantEagleAdapter      ← Playwright-based, searches gianteagle.com (login required for add-to-cart)
WalmartAdapter         ← Planned
TargetAdapter          ← Planned
CostcoAdapter          ← Planned
InstacartAdapter       ← Planned
```

### Authentication flow (log in once)

1. User selects a store that `RequiresLogin` and has no saved session
2. `LoginWindow` appears — user types username/password into a visible Playwright browser window
3. On successful login, `StorageStateHelper.SaveStorageStateAsync` saves cookies + localStorage to `auth/{store}-state.json`
4. Future runs reuse the saved session automatically — no password prompt
5. If the session expires, re-run the login flow once to refresh

### Store Models (`GroceryAgent.Contracts/StoreModels.cs`)

- `Product` — ProductId, Name, Category, Price, InStock, ImageUrl, StoreSku
- `SearchResult` — Query, Store, Products, TotalCount
- `CartItem` — ProductId, ProductName, Quantity, UnitPrice, LineTotal
- `CartSummary` — Store, Items, Total, ItemCount
- `CartResult` — Success, ProductId, Quantity, ErrorMessage, Cart

### Shopping Models (`GroceryAgent.Contracts/ShoppingModels.cs`)

- `ShoppingListRequest` — Items[], Store
- `ItemMatch` — Query, Feedback, MatchedProductId, MatchedProductName, Price, Confidence, InStock, Quantity
- `ProductSelection` — ProductId, ProductName, Quantity, Reasoning, IsAiSelected
- `CartResponse` — AddedItems[], Total, ApprovalRequired, SessionId

### Store Credentials (`GroceryAgent.Contracts/StoreCredentials.cs`)

Bound from user-secrets (dev) or environment variables (prod):

```csharp
public sealed class StoreCredentials
{
    public WholeFoodsCredentials WholeFoods { get; set; } = new();
    public GiantEagleCredentials GiantEagle { get; set; } = new();
}

public sealed class WholeFoodsCredentials
{
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? StorageStatePath { get; set; }
}
```

NVIDIA NIM settings (`NimSettings.cs`):

```csharp
public sealed class NimSettings
{
    public string? ApiKey { get; set; }
    public string? BaseUrl { get; set; } = "https://integrate.api.nvidia.com/v1";
    public string? Model { get; set; } = "meta/llama-3.1-8b-instruct";
}
```

---

## 4. Playwright Adapter

Used when no store API exists. Both WholeFoodsAdapter and GiantEagleAdapter use Playwright.

Responsibilities:

- Launch browser (Chromium, headless)
- Navigate to store search pages
- Dismiss cookie consent dialogs
- Select a store (to enable pricing)
- Search products
- Add to cart (**checkout is not implemented**)
- Capture cart summary
- Persist session via `StorageStateHelper` after login

### Key Findings (Prototype Testing)

| Store | Search URL | Search Without Login | Add-to-Cart Without Login | Notes |
|-------|-----------|---------------------|--------------------------|-------|
| Whole Foods | `https://www.wholefoodsmarket.com/alm/storefront?almBrandId=...&text={q}` | ✅ Yes | ❌ No (login required) | Direct product pages return 403 |
| Giant Eagle | `https://www.gianteagle.com/grocery/search?q={q}` | ✅ Yes | ❌ No (login required) | Cookie consent must be dismissed |
| Dummy Store | N/A (in-memory) | ✅ Yes | ✅ Yes | Test double with 18 products |

This means the prototype can search and display products without credentials, but cannot complete the add-to-cart flow against real stores without store login credentials. Use the one-time login flow to save a session.

---

# Security

## Secrets — Never Commit Credentials

### `.gitignore` blocks:

```text
*.secrets.json
appsettings.Secrets.json
secrets.json
auth/
*.pfx
*.pem
*.key
```

### Development — `dotnet user-secrets` (stored outside project, never committed):

```bash
# Store credentials
dotnet user-secrets --project src/GroceryAgent.Desktop set "StoreCredentials:WholeFoods:Username" "you@example.com"
dotnet user-secrets --project src/GroceryAgent.Desktop set "StoreCredentials:WholeFoods:Password" "your-password"
dotnet user-secrets --project src/GroceryAgent.Desktop set "StoreCredentials:WholeFoods:StorageStatePath" "auth/wholefoods-state.json"

# NVIDIA NIM API key
dotnet user-secrets --project src/GroceryAgent.Agent set "NVIDIA:NIM:ApiKey" "your-nim-api-key"
dotnet user-secrets --project src/GroceryAgent.Agent set "NVIDIA:NIM:BaseUrl" "https://integrate.api.nvidia.com/v1"
dotnet user-secrets --project src/GroceryAgent.Agent set "NVIDIA:NIM:Model" "meta/llama-3.1-8b-instruct"
```

### Production — Environment variables:

```bash
StoreCredentials__WholeFoods__Username=...
StoreCredentials__WholeFoods__Password=...
NVIDIA__NIM__ApiKey=...
```

### Session state files (`auth/`):

Playwright `storageState` JSON files are equivalent to being logged in. Protect them:

```bash
# Windows (PowerShell)
icacls "auth\wholefoods-state.json" /grant:r "$($env:USERNAME):(R)"

# Linux/macOS
chmod 600 auth/wholefoods-state.json
```

## Credential Boundary

| Layer | Sees Credentials? | Sees AI Data? |
|-------|-------------------|---------------|
| AI (`NimAiService`) | ❌ No | ✅ Yes (items, products, prices) |
| Store Adapters | ✅ Yes (login + session) | ❌ No |
| UI (`LoginWindow`) | ✅ Yes (user types password) | ❌ No |
| Orchestrator | ❌ No | ✅ Yes (only via IAiService results) |

## Human Approval Gate

Never allow:

```text
LLM → Checkout
```

Always require:

```text
LLM
  ↓
Populate Cart (add-to-cart only — no checkout)
  ↓
User Reviews Matched Items + Feedback
  ↓
User Approves or Rejects All
  ↓
(No checkout occurs — app stops at cart)
```

The desktop UI displays matched items with prices, your original item text, per-item feedback textboxes, and requires explicit "Approve" before proceeding. No checkout occurs without user confirmation — and checkout functionality is not implemented at all.

---

# Required Software

## .NET SDK

Download: https://dotnet.microsoft.com/download

Recommended: .NET 11 SDK

Verify: `dotnet --version`

## Visual Studio

Recommended: Visual Studio 2025 Community

Workloads: .NET Desktop Development (WPF), ASP.NET Development (for API, planned)

Alternative: VS Code

## Git

Download: https://git-scm.com/download

Verify: `git --version`

## Playwright

```bash
dotnet add package Microsoft.Playwright
playwright install chromium
```

## SQLite

Optional tool: https://sqlitebrowser.org

---

# NuGet Packages

## AI

```bash
dotnet add package Microsoft.SemanticKernel
dotnet add package Microsoft.SemanticKernel.Connectors.OpenAI
dotnet add package Microsoft.Extensions.Configuration.UserSecrets
```

Project: `GroceryAgent.Agent`

## Playwright

```bash
dotnet add package Microsoft.Playwright
```

Projects: `GroceryAgent.StoreAdapters`, `GroceryAgent.PlaywrightTests`

## Database

```bash
dotnet add package Microsoft.EntityFrameworkCore.Sqlite --version 9.0.0
dotnet add package Microsoft.EntityFrameworkCore.Design --version 9.0.0
```

Project: `GroceryAgent.Data`

Note: Version 9.0.0 used for .NET 11 compatibility.

## Logging

```bash
dotnet add package Serilog.AspNetCore
```

Projects: `GroceryAgent.Web`, `GroceryAgent.Api`, `GroceryAgent.Desktop`

## Validation

```bash
dotnet add package FluentValidation
```

Project: `GroceryAgent.Api`

## UI Frameworks

```bash
dotnet add package MudBlazor --version 9.14.0
```

Project: `GroceryAgent.Web` (reference only)

WPF is built-in with .NET 11 Windows SDK.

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
- ✅ Human approval gate (Approve/Reject All)
- ✅ Cart total displayed before approval
- ✅ Per-item feedback + retry with feedback
- ✅ Dynamic store dropdown based on available adapters
- ✅ One-time store login with session persistence (Playwright storageState)
- ✅ NVIDIA NIM integration for intent parsing + product selection
- ✅ AI quantity validation
- ✅ 64 unit tests passing
- ✅ Solution builds with 0 errors on .NET 11

## Phase 2 (Complete)

Goal: Store Search + Auth

Features:

- ✅ Product lookup with real store adapters (Whole Foods, Giant Eagle)
- ✅ Store login credential management (user-secrets)
- ✅ Session persistence (storageState) — log in once, reuse forever
- ✅ AI product selection with quantity validation
- ⬜ Price comparison across stores

## Phase 3 (Planned)

Goal: Cart Automation

Features:

- Manage quantities (partially done via AI quantity validation)
- Substitutions when out of stock

## Phase 4 (Planned)

Goal: Approval Workflow

Features:

- ✅ Cart review UI (implemented in prototype)
- ✅ Cost summary (implemented in prototype)
- ⬜ Checkout approval (checkout not implemented — out of scope)

## Phase 5 (Planned)

Goal: Full Household Assistant

Features:

- Pantry tracking
- Weekly meal planning
- Budget optimization
- Coupon discovery
- SQLite data layer
- ASP.NET Core API endpoint

---

# Current Status

## What Works

- Desktop WPF app launches and displays shopping list UI
- User enters natural language items (one per line)
- User selects a store from dynamic dropdown (Dummy Store, Whole Foods, Giant Eagle)
- Store login dialog appears when selecting a store without a saved session
- One-time login saves Playwright session to `auth/`; future runs reuse it automatically
- Agent searches store for each item and adds the best match to the cart
- AI (NVIDIA NIM via Semantic Kernel) selects best product and validates quantity
- Falls back to deterministic scoring when AI is not configured
- Cart total calculated and displayed
- User sees matched items with: your original item, store match, price, confidence, per-item feedback textbox
- User can add feedback per item and click "Retry with Feedback" to re-search
- User can Approve or Reject All
- No checkout occurs — app stops at the cart (checkout not implemented)
- All 64 unit tests pass
- Solution builds with 0 errors on .NET 11

## What Needs Credentials

- WholeFoodsAdapter add-to-cart requires Whole Foods/Amazon login (use one-time login flow)
- GiantEagleAdapter add-to-cart requires Giant Eagle login (use one-time login flow)
- Direct product detail pages return 403 on Whole Foods without login

## What Is Planned But Not Built

- ASP.NET Core API (`GroceryAgent.Api`)
- SQLite data layer (`GroceryAgent.Data`)
- Integration tests (`GroceryAgent.IntegrationTests`)
- Playwright UI tests (`GroceryAgent.PlaywrightTests`)
- Price comparison across stores
- Substitutions when out of stock

---

# Future Enhancements

- Voice interface
- Mobile app (.NET MAUI for iOS/Android)
- Receipt processing
- Nutrition tracking
- Family accounts
- Inventory recognition via photos
- Home Assistant integration