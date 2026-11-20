# Personal Grocery Agent
## Architecture Plan (C# + NVIDIA NIM + Playwright)

Version: 1.0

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

- Desktop web app
- Mobile browser access

Primary user:

- Single user (personal use only)

---

# High-Level Architecture

```text
┌────────────────────┐
│      Blazor UI     │
└─────────┬──────────┘
          │
          ▼
┌────────────────────┐
│   ASP.NET Core API │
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

- Blazor Server
- MudBlazor

Reasons:

- All C#
- High AI coding productivity
- Fast development

---

## Backend

- ASP.NET Core 9

Features:

- REST APIs
- Dependency Injection
- Logging
- Background jobs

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

---

## Browser Automation

Microsoft Playwright

Responsibilities:

- Authenticate websites
- Search products
- Add items to cart
- Capture pricing
- Complete checkout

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

---

# Solution Structure

```text
GroceryAgent.sln

src/

├── GroceryAgent.Web
│
├── GroceryAgent.Api
│
├── GroceryAgent.Agent
│
├── GroceryAgent.StoreAdapters
│
├── GroceryAgent.Playwright
│
├── GroceryAgent.Data
│
└── GroceryAgent.Contracts

tests/

├── GroceryAgent.UnitTests
│
├── GroceryAgent.IntegrationTests
│
└── GroceryAgent.PlaywrightTests
```

---

# Core Components

## 1. Agent Orchestrator

Responsibilities:

- Manage workflow
- Call NIM
- Call tools
- Maintain state

Example:

User says:

> Order groceries for tacos this week.

Flow:

1. Generate meal plan
2. Create ingredient list
3. Search stores
4. Populate cart
5. Request approval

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

## 3. Store Adapter Layer

Define interface:

```csharp
public interface IStoreAdapter
{
    Task<SearchResult> SearchAsync(string query);

    Task AddToCartAsync(
        string productId,
        int quantity);

    Task<CartSummary> GetCartAsync();
}
```

Implementations:

```text
WalmartAdapter
TargetAdapter
CostcoAdapter
InstacartAdapter
```

---

## 4. Playwright Adapter

Used only if no API exists.

Responsibilities:

- Launch browser
- Login
- Search products
- Add to cart
- Checkout

Browser state should persist.

---

# Security

## Secrets

Store:

- NIM API Keys
- Retail credentials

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

---

# Required Software

## .NET SDK

Download:

https://dotnet.microsoft.com/download

Recommended:

.NET 9 SDK or current LTS version

Verify:

```bash
dotnet --version
```

---

## Visual Studio

Recommended:

Visual Studio 2025 Community

Workloads:

- ASP.NET Development
- .NET Desktop Development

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
playwright install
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

---

## Playwright

```bash
dotnet add package Microsoft.Playwright
```

---

## Database

```bash
dotnet add package Microsoft.EntityFrameworkCore.Sqlite

dotnet add package Microsoft.EntityFrameworkCore.Design
```

---

## Logging

```bash
dotnet add package Serilog.AspNetCore
```

---

## Validation

```bash
dotnet add package FluentValidation
```

---

## Testing

```bash
dotnet add package xunit

dotnet add package FluentAssertions

dotnet add package coverlet.collector
```

---

# Initial Development Plan

## Phase 1

Goal:

Shopping List Builder

Features:

- Chat input
- NIM integration
- Shopping list generation

---

## Phase 2

Goal:

Store Search

Features:

- Product lookup
- Price comparison

---

## Phase 3

Goal:

Cart Automation

Features:

- Add items
- Manage quantities
- Substitutions

---

## Phase 4

Goal:

Approval Workflow

Features:

- Cart review
- Cost summary
- Checkout approval

---

## Phase 5

Goal:

Full Household Assistant

Features:

- Pantry tracking
- Weekly meal planning
- Budget optimization
- Coupon discovery

---

# Future Enhancements

- Voice interface
- Mobile app
- Receipt processing
- Nutrition tracking
- Family accounts
- Inventory recognition via photos
- Home Assistant integration