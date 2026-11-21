# First Prototype Task List

**Goal:** A minimal vertical slice where a user enters a natural language shopping list, selects a store, and the agent finds matching items, chooses suitable ones, and adds them to the cart — with human approval before proceeding. **The app never places an order; it stops at the cart.**

**Scope:** Phase 1 of the architecture plan (Shopping List Builder + Store Search + Auth + AI Product Selection), limited to available stores (Whole Foods, Giant Eagle) and the add-to-cart flow.

**UI:** Local desktop app using native WPF with XAML (switched from Blazor WebView due to WebView2 SDK dependency issues)

---

## 1. Project Setup & Infrastructure

- [x] Create `GroceryAgent.Web` Blazor Server project (kept for reference, not used in prototype)
- [x] Create `GroceryAgent.Desktop` WPF project with native XAML UI
- [x] Create `GroceryAgent.Contracts` with shared DTOs:
  - `ShoppingListRequest` (items: string[], store: string)
  - `ItemMatch` (query: string, feedback: string?, matchedProductId: string, matchedProductName: string, price: decimal, confidence: float, inStock: bool, quantity: int)
  - `ProductSelection` (productId: string, productName: string, quantity: int, reasoning: string?, isAiSelected: bool)
  - `CartResponse` (addedItems: ItemMatch[], total: decimal, approvalRequired: bool, sessionId: string)
- [x] Add `StoreModels` to Contracts: `Product`, `SearchResult`, `CartItem`, `CartSummary`, `CartResult`
- [x] Add `IStoreAdapter` interface to Contracts (StoreName, RequiresLogin, LoginAsync, LoginWithCredentialsAsync, SearchAsync, AddToCartAsync, GetCartAsync, ClearCartAsync)
- [x] Add `IStoreAdapterResolver` interface to Contracts (GetStoreNames, GetAdapter, RequiresLogin, HasSavedSession)
- [x] Add `IAiService` interface to Contracts (ParseShoppingItemsAsync, SelectBestProductAsync, IsConfigured)
- [x] Add `NimSettings` to Contracts (ApiKey, BaseUrl, Model)
- [x] Add `StoreCredentials` to Contracts (per-store credentials + StorageStatePath)
- [x] Configure Serilog logging
- [x] Add `GroceryAgent.Agent` project as the orchestration layer
- [x] Add `GroceryAgent.StoreAdapters` project
- [x] Add `GroceryAgent.StoreAdapters.Auth.StorageStateHelper` (save/load Playwright storageState session files)
- [x] `.gitignore` updated to block secrets and auth session files (`*.secrets.json`, `appsettings.Secrets.json`, `auth/`, `*.pfx`, `*.pem`, `*.key`)

## 2. Desktop User Interface (WPF + XAML)

- [x] Create `GroceryAgent.Desktop` WPF project
- [x] Build shopping list input page:
  - Text area for natural language shopping list items (one per line)
  - Store dropdown populated dynamically from available adapters (not hardcoded)
  - Store login status indicator (no login needed / session saved / login required)
  - "Find & Add to Cart" button
- [x] Build results page:
  - Matched items with: your original item text, store match, price, confidence, in-stock status
  - Per-item feedback textbox (optional user comments for retry)
  - Cart total estimate
  - "Reject All" / "Retry with Feedback" / "Approve & Proceed to Checkout" buttons
- [x] Build `LoginWindow` dialog:
  - Username + password fields for one-time store login
  - Enter key submission (IsDefault on Log In button)
  - Credentials used only inside store-adapter layer, never sent to AI
- [x] Show loading/error states during agent processing

## 3. Agent Orchestrator

- [x] Implement `AgentOrchestrator` service that:
  1. Receives shopping list + store selection
  2. Resolves store adapter via `IStoreAdapterResolver`
  3. Parses each natural language item via `ShoppingListService.ParseItems` (or `IAiService` if configured)
  4. Calls the store adapter to search for each item
  5. Gets deterministic best match from scoring logic (`SelectBestMatch`/`ScoreProduct`) — passed to AI as context/hint
  6. AI (`IAiService.SelectBestProductAsync`) selects best product and validates quantity; falls back to deterministic match if AI unavailable
  7. Adds selected items to cart via the adapter with AI-validated quantity
  8. Returns matched items and cart summary for user approval
- [x] Implement `RetryWithFeedbackAsync`: clears cart, re-searches each item with user feedback appended to query, rebuilds cart
- [x] Integrate NVIDIA NIM for intent parsing + product selection (use Microsoft.SemanticKernel + `Microsoft.SemanticKernel.Connectors.OpenAI`)
- [x] Implement human approval gate: cart is populated but **not** checked out until user confirms (checkout not implemented — app stops at cart)

## 4. Store Adapters (Playwright-based)

- [x] Implement `IStoreAdapter` interface in `GroceryAgent.Contracts`
- [x] Create `WholeFoodsAdapter` in `GroceryAgent.StoreAdapters` using Microsoft.Playwright
- [x] Create `GiantEagleAdapter` in `GroceryAgent.StoreAdapters` using Microsoft.Playwright
- [x] Create `DummyStoreAdapter` as a test double implementing `IStoreAdapter`
- [x] Implement browser launch, navigation to Whole Foods and Giant Eagle
- [x] Implement product search on Whole Foods website (works without login)
- [x] Implement product search on Giant Eagle website (works without login)
- [x] Implement one-time login flow: visible Playwright browser window, user types password, session saved to `auth/{store}-state.json`
- [x] Implement session reuse: adapter loads storageState on initialization, no password needed on future runs
- [x] Implement `RequiresLogin`, `LoginAsync`, `LoginWithCredentialsAsync` on all adapters
- [x] Implement product selection and add-to-cart (requires login for Whole Foods and Giant Eagle)
- [x] Implement cart summary retrieval

**Key finding:** Both Whole Foods and Giant Eagle browsing/search works without login.
- Whole Foods: `https://www.wholefoodsmarket.com/alm/storefront?almBrandId=...&text={query}`
- Giant Eagle: `https://www.gianteagle.com/grocery/search?q={query}`
Product names and prices are visible on search results pages for both stores.
However, **add-to-cart requires a store login** for both. Direct product detail pages return 403 on Whole Foods. Use the one-time login flow to save a session.

## 5. Item Matching & Selection Logic

- [x] Define matching criteria: product name similarity, category match, product ID match, in-stock preference
- [x] Implement scoring logic (`ScoreProduct`) to rank search results and pick the best match (deterministic)
- [x] AI (`NimAiService`) receives deterministic match as context/hint, makes final product selection, validates quantity
- [x] Handle cases where no suitable match is found (returns "Not found" match)
- [x] Handle out-of-stock items (returns "Out of stock" match, score penalty)

## 6. Data & Memory

- [ ] Store user preferences (favorite brands, budget limit) in SQLite
- [ ] Store session state (current cart, matched items awaiting approval)
- [ ] Persist Whole Foods login credentials securely (user-secrets in dev) — DONE for credentials, session state in `auth/` files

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

- [x] Store NIM API key and store credentials via `dotnet user-secrets` (dev) or environment variables (prod)
- [x] `.gitignore` blocks secrets files and `auth/` session files
- [x] Enforce human approval gate: no checkout without explicit user confirmation (`ApprovalRequired = true`)
- [x] Credential boundary: AI never sees usernames, passwords, API keys, cookies, or session tokens
- [x] Playwright `storageState` session files protected with filesystem permissions (`chmod 600` / PowerShell icacls)
- [ ] Log all agent actions for auditability (Serilog configured, must not log credentials)

## 9. Definition of Done

- [x] User can enter a natural language shopping list (e.g., "milk, eggs, bananas, almond butter")
- [x] User selects a store from dynamic dropdown (Dummy Store, Whole Foods, Giant Eagle)
- [x] Store login prompt appears when selecting a store without a saved session
- [x] One-time login saves Playwright session; future runs reuse it automatically
- [x] Agent searches store for each item and adds the best match to the cart
- [x] AI selects best product and validates quantity; falls back to deterministic scoring
- [x] User sees matched items with your original item, store match, price, confidence
- [x] User can add per-item feedback and click "Retry with Feedback"
- [x] User can Approve or Reject All
- [x] Cart total is displayed before approval
- [x] No checkout occurs without user approval — and checkout is not implemented at all
- [x] Solution builds with 0 errors on .NET 11
- [x] All 64 unit tests pass on .NET 11
- [x] Desktop app launches and displays Shopping List UI (WPF native XAML)

---

**Remaining work:** SQLite data layer → API endpoint → Integration tests → Playwright UI tests → Price comparison across stores → Substitutions when out of stock.

**Target framework:** .NET 11

**UI Framework:** WPF with native XAML (Blazor WebView attempted but WebView2 SDK dependency `Microsoft.Windows.SDK.NET` not available)