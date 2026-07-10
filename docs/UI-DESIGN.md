# SmartERP — UI Design System

Derived from the approved dashboard mockup. This document is the contract between the design
and the Angular implementation. Tokens live in [`client/smarterp-web/src/styles/tokens.css`](../client/smarterp-web/src/styles/tokens.css);
this file explains *why* they are what they are, and what the mockup implies for the API.

---

## 1. Shell

```
┌──────────────┬──────────────────────────────────────────────────────────┐
│              │  ☰   [🔍 Search here...]      ⛶   🔔6   ✉   👤 Souvik ▾  │  navbar, 64px
│  SmartERP    ├──────────────────────────────────────────────────────────┤
│              │                                                          │
│ ▸ Dashboard  │   Dashboard                        [ Customize ]         │  page header
│              │   🏠 / Dashboard                                         │  breadcrumb
│  MAIN        │                                                          │
│  Dashboard   │   ┌────────┐ ┌────────┐ ┌────────┐ ┌────────┐            │  KPI row
│  Calendar    │   │ Sales  │ │Purchase│ │Expense │ │ Profit │            │
│  Notif.  (5) │   └────────┘ └────────┘ └────────┘ └────────┘            │
│              │                                                          │
│  MODULES     │   ┌──────────────────────────┐ ┌───────────────────┐     │
│  HR & Payroll│   │  Sales Overview  (line)  │ │ Top Selling       │     │
│  Inventory   │   └──────────────────────────┘ └───────────────────┘     │
│  Sales       │                                                          │
│  Purchase    │   ┌────────┐ ┌────────┐ ┌────────┐ ┌────────┐            │  secondary stats
│  Finance     │   │Employee│ │Customer│ │ Stock  │ │Pending │            │
│  Reports     │   └────────┘ └────────┘ └────────┘ └────────┘            │
│  Settings    │                                                          │
│              │                                                          │
│  SETTINGS    │                                                          │
│  Users&Roles │                                                          │
│  Preferences │                                                          │
├──────────────┤                                                          │
│ 👤 Souvik    │                                                          │  profile footer
│    Admin   ▸ │                                                          │
└──────────────┴──────────────────────────────────────────────────────────┘
   260px                                                                    
```

| Metric | Token | Value |
| --- | --- | --- |
| Sidebar, expanded | `--erp-sidebar-width` | `260px` |
| Sidebar, collapsed rail | `--erp-sidebar-width-collapsed` | `72px` |
| Navbar height | `--erp-navbar-height` | `64px` |
| Page / card padding | `--erp-space-6` | `24px` |
| Gap between cards | `--erp-space-5` | `20px` |
| Card radius | `--erp-radius-lg` | `12px` |
| Button / input radius | `--erp-radius-md` | `8px` |
| Pill radius | `--erp-radius-pill` | `9999px` |

The sidebar has **two skins**, and the mockup uses both simultaneously: the Dashboard shows the
white expanded sidebar, while Employees / Products / Leave show a dark navy collapsed rail. So
`.sidebar--dark` is a *modifier*, independent of the light/dark page theme — not a consequence of it.

---

## 2. Colour

Full palette in [`tokens.css`](../client/smarterp-web/src/styles/tokens.css). The decisions worth stating:

### Two accent tokens, not one

`--erp-primary` is an accent **surface** that carries white text (primary button, active nav pill).
`--erp-primary-text` is the accent used **as text** on an ordinary surface (links, icon buttons).

They are the same value in light mode and diverge in dark mode, because they are measured against
different backgrounds:

| | Light | Dark |
| --- | --- | --- |
| `--erp-primary` (white text on it) | `#2563eb` → 5.17:1 | `#2563eb` → 5.17:1 |
| `--erp-primary-text` (on surface) | `#2563eb` → 5.17:1 | `#60a5fa` → 6.70:1 |

The instinct in dark mode is to lighten the button. Measured, that fails: white on `#3b82f6` is
**3.68:1**. The button holds; only the text accent lifts.

### Semantic surface ≠ semantic text

`#10b981` is a good chip background and an illegible label (2.5:1 on white). Every semantic colour
therefore has a separate `-text` token:

| Use | Token | Ratio |
| --- | --- | --- |
| `+12.5%` delta up | `--erp-success-text` `#047857` | 5.48:1 |
| `-3.6%` delta down | `--erp-danger-text` `#dc2626` | 4.83:1 |
| `Active` pill | `#065f46` on `#d1fae5` | 6.78:1 |
| `Inactive` pill | `#b91c1c` on `#fee2e2` | 5.30:1 |

### Never colour alone

The delta line renders an **arrow glyph** and an `aria-label` ("increased 12.5 percent") alongside
the colour. Status pills render **text**, not a bare coloured dot. A red/green colour-blind user
looking at `+12.5%` and `-3.6%` sees two identical greys otherwise.

### Contrast is gated, not hoped for

`build/probes/contrast-check.ps1` computes WCAG 2.1 ratios for all 46 meaningful pairs and **exits
non-zero on failure**. The first run failed 6 of 23 — the palette read off the mockup was not
accessible as drawn. Current state:

```
PASS - all 44 gated pairs meet their threshold (2 exempt).
```

The 2 exemptions are `text-disabled`, excluded by WCAG 2.1 SC 1.4.3 ("text that is part of an
inactive user interface component"). Darkening disabled text until it clears 3:1 makes it look
enabled — the worse failure.

---

## 3. Typography

Inter, falling back to the OS UI stack. Admin consoles run small: body is **14px**, table body 13px.

| Token | Size | Used for |
| --- | --- | --- |
| `--erp-text-2xl` | 28px | KPI value (`₹25,60,000`) |
| `--erp-text-xl` | 22px | Page title |
| `--erp-text-lg` | 18px | Card / section heading |
| `--erp-text-base` | 14px | Body default |
| `--erp-text-sm` | 13px | Table body |
| `--erp-text-xs` | 12px | Breadcrumb, `Showing 1 to 10 of 128 entries` |

### Tabular figures are mandatory

Every money column sets `font-variant-numeric: tabular-nums lining-nums`. Without it a column of
`₹` amounts jitters horizontally as digits change width and the decimal points stop lining up.
In a table of currency that is not a nicety.

---

## 4. Number and date formatting

The mockup reads **`₹25,60,000`** — that is Indian digit grouping (2,2,3), **not** `2,560,000`.

| Concern | Rule |
| --- | --- |
| Locale | `en-IN` throughout. `LOCALE_ID` in Angular; `NeutralLanguage` in `Directory.Build.props`. |
| Currency | `₹`, symbol-narrow, 2 decimals in forms, 0 decimals on KPI cards |
| Grouping | `25,60,000` (lakh) — Angular's `currency` pipe under `en-IN` does this natively |
| Dates | `dd/MM/yyyy` in UI. **UTC in transit and at rest**; the client localises. |
| GST | line-level `Tax (%)`, defaulting to 18% |

> Angular's `registerLocaleData(localeEnIn)` must be called in `main.ts`, or the `currency` pipe
> silently falls back to `en-US` grouping and every figure on the dashboard is subtly wrong.

---

## 5. Components inventory

Extracted from the six screens in the mockup.

| Component | Appears in | Notes |
| --- | --- | --- |
| `ErpSidebarComponent` | all | sectioned, collapsible, role-filtered, dark-skin modifier |
| `ErpNavbarComponent` | all | search, fullscreen, notifications badge, mail, profile menu |
| `ErpBreadcrumbComponent` | all | home icon + trail, driven by route data |
| `ErpPageHeaderComponent` | all | title + breadcrumb left, primary action slot right |
| `ErpKpiCardComponent` | Dashboard | tinted bg, solid icon tile, delta line with arrow |
| `ErpStatCardComponent` | Dashboard | white bg, soft circular icon, optional "View Details" link |
| `ErpLineChartComponent` | Dashboard | solid current vs dashed previous series |
| `ErpBarChartComponent` | Reports | single series, daily buckets |
| `ErpDataTableComponent` | Employees, Products | `#` col, sort, status pill, row actions, pager |
| `ErpStatusPillComponent` | tables | success / danger / warning / neutral |
| `ErpConfirmDialogComponent` | delete actions | |
| `ErpToastService` | global | success / error / warning / info |
| `ErpLoadingSpinnerComponent` | global | route + HTTP interceptor driven |
| `ErpLineItemsGridComponent` | Invoice | add/remove rows, live per-line amount |
| `ErpTotalsPanelComponent` | Invoice | Sub Total → Discount → Tax → Total |
| `ErpFileUploadComponent` | Leave, Product, Employee | |
| `ErpEmptyStateComponent` | all lists | |

### Table conventions

- Leading `#` ordinal column (not the primary key — the mockup shows `1..10`, per page)
- `Status` renders a pill, never raw text
- `Actions` column: pencil (`--erp-primary-text`), trash (`--erp-danger-text`), icon-buttons with
  `aria-label`, right-aligned
- Footer: `Showing {from} to {to} of {total} entries` + numeric pager with ellipsis
- Page sizes 10 / 25 / 50 / 100 — capped by `PagedRequest.MaxPageSize = 100` server-side

---

## 6. What the mockup implies for the API

This is the part that is not cosmetic.

### 6.1 The dashboard spans five services

`Total Sales`, `Total Purchase`, `Total Expenses`, `Total Profit`, `Total Employees`,
`Total Customers`, `Stock Alerts`, `Pending Invoices` — that is Sales, Purchase, Finance, HR and
Inventory on one screen.

No single service can answer it, and the topology forbids joining across their databases. Eight
sequential HTTP fan-out calls from the gateway would make the dashboard the slowest page in the
product and couple its uptime to all five services.

**Therefore: the Reporting service owns a read model**, projected from integration events
(`InvoiceRaised`, `PurchaseOrderReceived`, `ExpenseRecorded`, `EmployeeCreated`, `StockLevelChanged`).
The dashboard is one query against one denormalised table. The mockup independently justifies the
Reporting service that was already in the topology.

Consequence to accept and document: dashboard figures are **eventually consistent**, typically
sub-second behind. For an ERP dashboard that is correct. For the invoice total on the invoice
itself, it would not be — that is read from Sales, strongly consistent.

### 6.2 Endpoints the mockup pins down

```
GET /api/dashboard/summary
    -> { totalSales, totalPurchase, totalExpenses, totalProfit,
         salesDeltaPct, purchaseDeltaPct, expensesDeltaPct, profitDeltaPct,
         totalEmployees, employeesDelta,
         totalCustomers, customersDelta,
         stockAlerts, pendingInvoices }

GET /api/dashboard/sales-overview?year=2026
    -> { currentYear: [12 decimals], previousYear: [12 decimals] }   // Jan..Dec

GET /api/dashboard/top-products?take=5
    -> [ { productId, name, imageUrl, unitsSold, revenue } ]

GET /api/reports/sales?from=&to=
    -> { totalSales, totalOrders, totalCustomers, averageOrderValue,
         daily: [ { date, amount } ] }
```

Every delta (`+12.5% from last month`) is **month-over-month**, computed server-side. The client
must not derive it — two clients would round it differently.

### 6.3 Invoice line schema, fixed by the mockup

The Sales Invoice screen shows per-line `Quantity`, `Unit Price`, `Discount (%)`, `Tax (%)`,
`Amount`, rolling up to `Sub Total` → `Discount` → `Tax (18%)` → `Total Amount`.

So discount and tax are **per line**, not per invoice, and the invoice-level `Tax (18%)` label is a
*derived summary* of the line taxes, correct only when every line shares a rate. `InvoiceLine`
carries `DiscountPercent` and `TaxPercent`; `Invoice` stores the computed totals so a historical
invoice never re-prices when a product's GST rate changes.

### 6.4 Reconciling with the original module spec

| Original spec card | Mockup card | Resolution |
| --- | --- | --- |
| Total Employees | Total Employees | keep |
| Total Sales | Total Sales | keep |
| Total Purchase | Total Purchase | keep |
| Low Stock | Stock Alerts | same thing, mockup's name wins |
| Pending Orders | Pending Invoices | **both** — distinct concepts (SO not yet invoiced vs invoice not yet paid) |
| Total Products | — | keep, as a secondary stat |
| — | Total Expenses | add (Finance) |
| — | Total Profit | add (derived: sales − purchase − expenses) |
| — | Total Customers | add (Sales) |
| — | Top Selling Products | add |
| Recent Activities | — | keep, as an optional panel below the fold |
| Revenue Chart + Monthly Sales Chart | Sales Overview | one line chart, current vs previous year |

The mockup also introduces nav entries absent from the original spec — **Calendar**, **Notifications**,
**Users & Roles**, **Preferences**, and a **Customize Dashboard** action. Treated as scope to confirm,
not silently built.

---

## 7. Theming

```html
<html data-theme="light">   <!-- or "dark" -->
```

A `ThemeService` writes `data-theme` on `<html>`, persists to `localStorage`, and defaults from
`prefers-color-scheme`. Every colour resolves through a custom property, so the switch is one
attribute and no stylesheet reload.

Dark mode is **not an inversion**. Surfaces get *lighter* as they come forward — `--erp-bg` `#0b1120`
→ `--erp-surface` `#131c2e` → `--erp-surface-raised` `#18233a` — because shadows stop reading against
a dark ground, and elevation has to be carried by luminance instead.

---

## 8. Accessibility floor

- Every gated colour pair clears WCAG 2.1 AA, enforced by `contrast-check.ps1` in CI
- Visible `:focus-visible` ring on every interactive element — admin users live on the keyboard, and
  an invisible focus ring in a twelve-field invoice form is a daily tax on them
- Colour is never the sole carrier of meaning (deltas get arrows, pills get text)
- `prefers-reduced-motion` collapses all durations to `0ms`
- `forced-colors` mode gets explicit borders on pills and KPI cards, which otherwise vanish
- Icon-only buttons (pencil, trash, fullscreen) carry `aria-label`
- Charts ship an accompanying data table, visually hidden — a line chart is unreadable to a screen
  reader no matter how good the alt text is
