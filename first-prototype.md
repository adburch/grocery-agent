# First Prototype Task List

**Goal:** A minimal vertical slice where a user enters a natural language shopping list, selects Whole Foods as the store, and the agent finds matching items, chooses suitable ones, and adds them to the cart — with human approval before checkout.

**Scope:** Phase 1 of the architecture plan (Shopping List Builder + Store Search), limited to a single store (Whole Foods) and the add-to-cart flow.

---

## 1. Project Setup & Infrastructure

- [x] Create `GroceryAgent.Web` Blazor Server project with a simple shopping list input page
- [ ] Create `GroceryAgent.Api` project with a `/api/shopping` endpoint to receive the list and store selection
- [x] Create `GroceryAgent.Contracts` with shared DTOs:
  - `ShoppingListRequest` (items: string[], store: string)
  - `ItemMatch` (query: string, matchedProductId: string, matchedProductName: string, price: decimal, confidence: float)
  - `CartResponse` (addedItems: ItemMatch[], total: decimal, approvalRequired: bool)
- [x] Add `StoreModels` to Contracts: `Product`, `SearchResult`, `CartItem`, `CartSummary`, `CartResult`
- [x] Add `IStoreAdapter` interface to Contracts
- [x] Configure Serilog logging in Web project
- [x] Add `GroceryAgent.Agent` project as the orchestration layer
- [x] Add `GroceryAgent.StoreAdapters` project

## 2. User Interface (Blazor)

- [x] Build a page with:
  - Text area for natural language shopping list items (one per line)
  - Store dropdown (pre-selected: Whole Foods)
  - "Find & Add to Cart" button
- [x] Display results:
  - Matched items with store product name, price, and confidence score
  - Cart total estimate
  - "Approve & Proceed to Checkout" / "Reject" buttons
- [x] Show loading/error states during agent processing
- [x] Wire page to `AgentOrchestrator` via DI (replaces mock data)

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

## 4. Whole Foods Store Adapter (Playwright-based)

- [x] Implement `IStoreAdapter` interface in `GroceryAgent.Contracts`
- [x] Create `WholeFoodsAdapter` in `GroceryAgent.StoreAdapters` using Microsoft.Playwright
- [x] Create `DummyStoreAdapter` as a test double implementing `IStoreAdapter`
- [x] Implement browser launch, navigation to Whole Foods
- [x] Implement product search on Whole Foods website (works without login)
- [ ] Implement product selection and add-to-cart (requires login - limitation discovered)
- [x] Implement cart summary retrieval

**Key finding:** Whole Foods browsing/search works without login at `https://www.wholefoodsmarket.com/alm/storefront?almBrandId=...&text={query}`. Product names and prices are visible on the search results page. However, **add-to-cart requires a Whole Foods/Amazon login**. Direct product detail pages return 403. This means the prototype can search and display products, but cannot complete the add-to-cart flow without credentials.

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
- [ ] Unit tests for NIM response parsing
- [ ] Integration tests for API endpoint
- [ ] Playwright tests for Whole Foods adapter

## 8. Security & Compliance

- [ ] Store NIM API key and Whole Foods credentials via `dotnet user-secrets`
- [x] Enforce human approval gate: no checkout without explicit user confirmation (`ApprovalRequired = true`)
- [ ] Log all agent actions for auditability

## 9. Definition of Done

- [x] User can enter a natural language shopping list (e.g., "milk, eggs, bananas, almond butter")
- [x] User selects Whole Foods as the store
- [x] Agent searches store for each item and adds the best match to the cart (using DummyStoreAdapter; WholeFoodsAdapter searches but add-to-cart requires login)
- [x] User sees matched items with prices and can approve or reject
- [x] Cart total is displayed before approval
- [x] No checkout occurs without user approval
- [x] Solution builds with 0 errors
- [x] All 57 unit tests pass

---

**Remaining work:** Whole Foods add-to-cart (requires login), NVIDIA NIM integration, API endpoint, SQLite data layer, security/secrets.

**Order of implementation (remaining):** Whole Foods add-to-cart with credentials → 3 (NIM) → 6 → 7 → 8
