# First Prototype Task List

**Goal:** A minimal vertical slice where a user enters a natural language shopping list, selects a store, and the agent finds matching items, chooses suitable ones, and adds them to the cart — with human approval before checkout.

**Scope:** Phase 1 of the architecture plan (Shopping List Builder + Store Search), limited to a single store (Whole Foods) and the add-to-cart flow.

**UI:** Local desktop app using native WPF with XAML (switched from Blazor WebView due to WebView2 SDK dependency issues)

---

## 1. Project Setup & Infrastructure

- [x] Create `GroceryAgent.Web` Blazor Server project (kept for reference, not used in prototype)
- [x] Create `GroceryAgent.Desktop` WPF project with native XAML UI
- [x] Create `GroceryAgent.Contracts` with shared DTOs:
  - `ShoppingListRequest` (items: string[], store: string)
  - `ItemMatch` (query: string, matchedProductId: string, matchedProductName: string, price: decimal, confidence: float)
  - `CartResponse` (addedItems: ItemMatch[], total: decimal, approvalRequired: bool)
- [x] Add `StoreModels` to Contracts: `Product`, `SearchResult`, `CartItem`, `CartSummary`, `CartResult`
- [x] Add `IStoreAdapter` interface to Contracts
- [x] Configure Serilog logging
- [x] Add `GroceryAgent.Agent` project as the orchestration layer
- [x] Add `GroceryAgent.StoreAdapters` project

## 2. Desktop User Interface (WPF + XAML)

- [x] Create `GroceryAgent.Desktop` WPF project
- [x] Build shopping list input page:
  - Text area for natural language shopping list items (one per line)
  - Store dropdown (pre-selected: Whole Foods)
  - "Find & Add to Cart" button
- [x] Build results page:
  - Matched items with store product name, price, and confidence score
  - Cart total estimate
  - "Approve & Proceed to Checkout" / "Reject" buttons
- [x] Show loading/error states during agent processing

## 3. Agent Orchestrator

- [x] Implement `AgentOrchestrator` service that:
  1. Receives shopping list + store selection
  2. Parses each natural language item via `ShoppingListService.ParseItems`
  3. Calls the store adapter (`IStoreAdapter`) to search for each item
  4. Selects the best match using scoring logic (`SelectBestMatch`/`ScoreProduct`)
  5. Adds selected items to cart via the adapter
  6. Returns matched items and cart summary for user approval
- [ ] Integrate NVIDIA NIM for intent parsing (use Microsoft.SemanticKernel)
- [x] Implement human approval gate: cart is populated but **not** checked out until user confirms

## 4. Store Adapters (Playwright-based)

- [x] Implement `IStoreAdapter` interface in `GroceryAgent.Contracts`
- [x] Create `WholeFoodsAdapter` in `GroceryAgent.StoreAdapters` using Microsoft.Playwright
- [x] Create `GiantEagleAdapter` in `GroceryAgent.StoreAdapters` using Microsoft.Playwright
- [x] Create `DummyStoreAdapter` as a test double implementing `IStoreAdapter`
- [x] Implement browser launch, navigation to Whole Foods and Giant Eagle
- [x] Implement product search on Whole Foods website (works without login)
- [x] Implement product search on Giant Eagle website (works without login)
- [ ] Implement product selection and add-to-cart (requires login - limitation discovered for both stores)
- [x] Implement cart summary retrieval

**Key finding:** Both Whole Foods and Giant Eagle browsing/search works without login.
- Whole Foods: `https://www.wholefoodsmarket.com/alm/storefront?almBrandId=...&text={query}`
- Giant Eagle: `https://www.gianteagle.com/grocery/search?q={query}`
Product names and prices are visible on search results pages for both stores.
However, **add-to-cart requires a store login** for both. Direct product detail pages return 403 on Whole Foods. This means the prototype can search and display products, but cannot complete the add-to-cart flow without credentials.

## 5. Item Matching & Selection Logic

- [x] Define matching criteria: product name similarity, category match, product ID match, in-stock preference
- [x] Implement scoring logic (`ScoreProduct`) to rank search results and pick the best match
- [x] Handle cases where no suitable match is found (returns "Not found" match)
- [x] Handle out-of-stock items (returns "Out of stock" match, score penalty)

## 6. Data & Memory

- [ ] Store user preferences (favorite brands, budget limit) in SQLite
- [ ] Store session state (current cart, matched items awaiting approval)
- [ ] Persist Whole Foods login credentials securely (user-secrets in dev)

## 7. Testing

- [x] Unit tests for store models (`ShoppingModelsTests` - 5 tests)
- [x] Unit tests for dummy store adapter (`DummyStoreAdapterTests` - 15 tests)
- [x] Unit tests for agent orchestrator (`AgentOrchestratorTests` - 15 tests)
- [x] Unit tests for item matching/scoring logic (covered in `AgentOrchestratorTests`)
- [x] Unit tests for Whole Foods adapter (`WholeFoodsAdapterTests` - 7 tests)
- [x] Unit tests for Giant Eagle adapter (`GiantEagleAdapterTests` - 7 tests)
- [ ] Unit tests for NIM response parsing
- [ ] Integration tests for API endpoint
- [ ] Playwright tests for Whole Foods adapter

## 8. Security & Compliance

- [ ] Store NIM API key and store credentials via `dotnet user-secrets`
- [x] Enforce human approval gate: no checkout without explicit user confirmation (`ApprovalRequired = true`)
- [ ] Log all agent actions for auditability

## 9. Definition of Done

- [x] User can enter a natural language shopping list (e.g., "milk, eggs, bananas, almond butter")
- [x] User selects a store (Whole Foods, Giant Eagle, Walmart, Target, Costco, Instacart)
- [x] Agent searches store for each item and adds the best match to the cart (using DummyStoreAdapter for full add-to-cart; WholeFoodsAdapter/GiantEagleAdapter search but add-to-cart requires login)
- [x] User sees matched items with prices and can approve or reject
- [x] Cart total is displayed before approval
- [x] No checkout occurs without user approval
- [x] Solution builds with 0 errors on .NET 11
- [x] All 64 unit tests pass on .NET 11
- [x] Desktop app launches and displays Shopping List UI (WPF native XAML)

---

**Remaining work:** Store add-to-cart with credentials → NVIDIA NIM integration → API endpoint → SQLite data layer → security/secrets.

**Target framework:** .NET 11 (upgraded from .NET 9 per current dotnet.microsoft.com release)

**UI Framework:** WPF with native XAML (Blazor WebView attempted but WebView2 SDK dependency `Microsoft.Windows.SDK.NET` not available)