# First Prototype Task List

**Goal:** A minimal vertical slice where a user enters a natural language shopping list, selects Whole Foods as the store, and the agent finds matching items, chooses suitable ones, and adds them to the cart — with human approval before checkout.

**Scope:** Phase 1 of the architecture plan (Shopping List Builder + Store Search), limited to a single store (Whole Foods) and the add-to-cart flow.

---

## 1. Project Setup & Infrastructure

- [ ] Create `GroceryAgent.Web` Blazor Server project with a simple shopping list input page
- [ ] Create `GroceryAgent.Api` project with a `/api/shopping` endpoint to receive the list and store selection
- [ ] Create `GroceryAgent.Contracts` with shared DTOs:
  - `ShoppingListRequest` (items: string[], store: string)
  - `ItemMatch` (query: string, matchedProductId: string, matchedProductName: string, price: decimal, confidence: float)
  - `CartResponse` (addedItems: ItemMatch[], total: decimal, approvalRequired: bool)
- [ ] Configure Serilog logging in Web and Api projects
- [ ] Set up SQLite database in `GroceryAgent.Data` for storing preferences and session state
- [ ] Add `GroceryAgent.Agent` project as the orchestration layer

## 2. User Interface (Blazor)

- [ ] Build a page with:
  - Text area for natural language shopping list items (one per line)
  - Store dropdown (pre-selected: Whole Foods)
  - "Find & Add to Cart" button
- [ ] Display results:
  - Matched items with store product name, price, and confidence score
  - Cart total estimate
  - "Approve & Proceed to Checkout" / "Reject" buttons
- [ ] Show loading/error states during agent processing

## 3. Agent Orchestrator

- [ ] Implement `AgentOrchestrator` service that:
  1. Receives shopping list + store selection
  2. Calls NVIDIA NIM to normalize/parse each natural language item into a structured query (brand, category, quantity, preferences)
  3. Calls the Whole Foods store adapter to search for each item
  4. Selects the best match for each item
  5. Adds selected items to cart via the adapter
  6. Returns matched items and cart summary for user approval
- [ ] Integrate NVIDIA NIM for intent parsing (use Microsoft.SemanticKernel)
- [ ] Implement human approval gate: cart is populated but **not** checked out until user confirms

## 4. Whole Foods Store Adapter (Playwright-based)

- [ ] Implement `IStoreAdapter` interface in `GroceryAgent.Contracts`:
  - `Task<SearchResult> SearchAsync(string query)`
  - `Task AddToCartAsync(string productId, int quantity)`
  - `Task<CartSummary> GetCartAsync()`
- [ ] Create `WholeFoodsAdapter` in `GroceryAgent.StoreAdapters` using Microsoft.Playwright
- [ ] Implement browser launch, login persistence (session storage), and navigation to Whole Foods
- [ ] Implement product search on Whole Foods website
- [ ] Implement product selection and add-to-cart
- [ ] Implement cart summary retrieval (items + total)

## 5. Item Matching & Selection Logic

- [ ] Define matching criteria: product name similarity, brand preference, price range, category
- [ ] Implement scoring logic to rank search results and pick the best match
- [ ] Handle cases where no suitable match is found (flag for user review)
- [ ] Handle out-of-stock items (skip or suggest substitute)

## 6. Data & Memory

- [ ] Store user preferences (favorite brands, budget limit) in SQLite
- [ ] Store session state (current cart, matched items awaiting approval)
- [ ] Persist Whole Foods login credentials securely (user-secrets in dev)

## 7. Testing

- [ ] Unit tests for item matching/scoring logic (`GroceryAgent.UnitTests`)
- [ ] Unit tests for NIM response parsing (`GroceryAgent.UnitTests`)
- [ ] Integration tests for API endpoint (`GroceryAgent.IntegrationTests`)
- [ ] Playwright tests for Whole Foods adapter (`GroceryAgent.PlaywrightTests`)

## 8. Security & Compliance

- [ ] Store NIM API key and Whole Foods credentials via `dotnet user-secrets`
- [ ] Enforce human approval gate: no checkout without explicit user confirmation
- [ ] Log all agent actions for auditability

## 9. Definition of Done

- [ ] User can enter a natural language shopping list (e.g., "milk, eggs, bananas, almond butter")
- [ ] User selects Whole Foods as the store
- [ ] Agent searches Whole Foods for each item and adds the best match to the cart
- [ ] User sees matched items with prices and can approve or reject
- [ ] Cart total is displayed before approval
- [ ] No checkout occurs without user approval
- [ ] Solution builds with 0 errors

---

**Order of implementation:** 1 → 2 → 5 → 3 → 4 → 6 → 7 → 8 → 9
