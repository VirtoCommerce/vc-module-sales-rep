# Virto Commerce Sales Rep Module

The Sales Rep module turns selected users into sales representatives who serve a defined set of customer organizations. It provides a back-office application for administrators to create, assign and manage reps, and a storefront GraphQL (X-API) surface that lets a B2B storefront show the reps supporting an organization, the customers a rep serves, their orders, and dashboard statistics (order purchases, carts/projects and customer counters).

<!-- TODO: add a hero screenshot of the Sales Reps app once available, e.g.
<img width="1902" alt="Sales Reps admin app" src="https://github.com/user-attachments/assets/..." /> -->

## Key features

* Manage sales representatives from a dedicated back-office app — create, edit, block/unblock and delete
* Assign a rep the customer organizations they serve (a per-organization role); a global role marks a user as a rep without tying them to any specific customer
* Manage the rep's login account: store, password and lockout
* Model a rep from existing platform data (a contact, a login account and a role) with no new database tables
* Let buyers see the sales reps supporting their organization
* Let reps see the customers they serve, each with the rep's latest order for that customer
* Show a customer information card — organization, primary contact and account type
* List and filter the orders a rep created for their customers
* Show dashboard **statistics** for a rep — order purchases, average order value and order counts, with period-over-period comparison, converted to one currency
* Add cart/project statistics (e.g. *active projects*) and *my-customers* counters (customers who ordered in a period, new customers)
* Show inline per-customer purchase figures on the customers list (YTD / prior-year totals, order counts, first/last order) via a batched per-row statistics field — no N+1
* Filter the orders/customers lists and every statistics block by a single, optional, server-defined **filter rule** (aggregated order statuses / cart kinds / customer segments), and order the lists by a server-defined **sort rule** (orders: *recent* / *total*; customers: *my last orders* / *ytd purchases* / *name*; top sellers: *by units* / *by revenue*) — one rule name per axis, with an optional X-Order-style `:asc`/`:desc` suffix to reverse a rule where that's meaningful; both filter and sort are overridable per project
* Rank a rep's **top-selling products** (dashboard + per-customer) by units or revenue over a period, optionally within a product category
* Scope the orders list to an optional created-date **period**
* Send a push notification and/or email to the members of a customer organization
* Publish a shopping list (wishlist) to a customer organization the rep serves — its members open it read-only ("Recommended by your Sales Rep") and add items to their cart, with an optional email/push notification
* Share a curated **documents library** with sales reps — a back-office manager uploads categorized sales materials (price lists, catalogs, guides), optionally pinning one and annotating summary / page count / preview; reps browse, search and download them from the storefront
* Show a rep an **activity feed** of their customers — orders placed, customers assigned, and (from Google Analytics 4) searches, product views and sign-ins — merged newest-first with per-category counters
* Show **customer insights** per customer or across all of them: top/recent search phrases, browsed products, last sign-in and visit count, sourced from tracked storefront activity
* Diagnose the Google Analytics connection from the back office — a staged checklist ending in a probe that runs the real feature query
* Toggle the storefront Sales Rep UI per store

## Screenshots

<!-- TODO: add back-office screenshots (Sales Reps list, details blade) as GitHub asset images, e.g.
<img width="822" alt="Sales Reps list" src="https://github.com/user-attachments/assets/..." />

---

<img width="847" alt="Sales Rep details" src="https://github.com/user-attachments/assets/..." /> -->

## XAPI Specification

The storefront queries are exposed on a dedicated scoped schema at `POST /graphql/sales-rep` (with a GraphiQL UI at `/ui/graphiql/sales-rep`). Every query requires an authenticated caller and is store- and membership-scoped, so a rep only sees the customers they serve and a buyer only sees their own reps. The one store-wide read is `salesRepCoupons`: a store's public coupons, the same for every rep of that store.

> **Authentication.** Every query needs a bearer token. When the rep's login account is **store-bound**, the `POST /connect/token` password grant must include the `storeId` form parameter (e.g. `storeId=B2B-store`) — otherwise the grant fails with `400 invalid_grant`.

### Query

The sales reps supporting the caller's organization:

```graphql
{
  customerSalesReps(storeId: "B2B-store", first: 10) {
    totalCount
    items {
      id
      fullName
      about
      photoUrl
      emails
      phones
    }
  }
}
```

---

The customer organizations the current rep serves, each with the rep's most recent order for that customer and inline purchase figures. Supports keyword search and paging, an optional **sort rule** (`sort` — a `salesRepCustomerSortRules` name, optionally with a `:asc`/`:desc` direction suffix; default *my last orders*), and an optional **filter rule** (`filter` — a `salesRepCustomerFilterRules` segment; default *All* = every served customer). Request one or more aliased `orderStatistics(from, to)` blocks per row for the YTD / prior-year purchase columns:

```graphql
{
  # Append `:asc`/`:desc` to the sort rule to flip its natural direction (e.g. "name:desc"); omit the suffix for the rule's default.
  salesRepCustomers(storeId: "B2B-store", cultureName: "en-US", first: 20, sort: "my-last-orders") {
    totalCount
    items {
      organizationId
      organizationName
      accountId       # external/display account id (Member.OuterId); null when unset
      accountType     # business category, e.g. "Garden Center"
      iconUrl
      address {
        line1
        city
        regionName
        postalCode
        countryCode
      }
      # Inline per-row purchase columns — one aggregate query per distinct range for the whole page (no N+1).
      # Defaults to the store's currency (then the platform primary); pass currencyCode to override per column.
      ytd: orderStatistics(from: "2026-01-01T00:00:00Z", to: "2026-12-31T23:59:59Z") {
        total { amount formattedAmount }
        count
      }
      lastYear: orderStatistics(from: "2025-01-01T00:00:00Z", to: "2025-12-31T23:59:59Z") {
        total { amount formattedAmount }
      }
      lastOrder {
        number
        createdDate
        status
        statusDisplayValue
        total {
          amount
          formattedAmount
          currency {
            code
          }
        }
        itemsCount      # number of distinct line items
        itemsQuantity   # total units (sum of line-item quantities)
      }
    }
  }
}
```

The `address` is structured (the default organization address, or its first) — the storefront formats it for display, e.g. `City, Region`. It's loaded only when selected: requesting `address` loads the organization's addresses; omit it and only scalar columns (`organizationName`, `iconUrl`, …) are read.

---

A single customer information card:

```graphql
{
  salesRepCustomer(organizationId: "7b8c...") {
    organizationId
    organizationName
    accountType
    iconUrl
    phone
    address {
      line1
      city
      regionName
      postalCode
      countryCode
    }
    primaryContact {
      fullName
      emails
      phones
    }
  }
}
```

---

The orders the rep created for their customers, paged, ordered by an optional **sort rule** (`sort` — a `salesRepOrderSortRules` name; default *recent*, or *total* by order value — biggest first, or `total:asc` for smallest) and filtered by an optional **filter rule** (`filter` — a `salesRepOrderFilterRules` status). Add `organizationId` to scope to one customer, and an optional `period` to scope by created date:

```graphql
{
  salesRepOrders(
    storeId: "B2B-store"
    filter: "New"
    sort: "recent"
    period: { from: "2026-05-01T00:00:00Z", to: "2026-05-31T23:59:59Z" }
    first: 20
  ) {
    totalCount
    items {
      id
      number
      organizationName
      createdDate
      status
      statusDisplayValue
      total {
        amount
        formattedAmount
        currency {
          code
        }
      }
      itemsCount      # number of distinct line items
      itemsQuantity   # total units (sum of line-item quantities)
    }
  }
}
```

---

#### Customer orders (VCST-5733)

`salesRepOrders` answers "orders **I** placed" and backs the dashboard's *My recent orders* widget and the
statistics. `salesRepCustomerOrders` answers a different question — **every** order of the customers the rep
serves, whoever placed it — and `salesRepCustomerOrder` opens one of them read-only. Both are scoped by the
same gate as the rest of the module (`sales-rep:access` memberships); `organizationId` only ever narrows that
set, and an organization the rep does not serve returns nothing rather than falling back to all of them.

Unlike the rule-based lists above, these two follow **X-Order's** shape: `filter` is a search phrase, `facet`
names index fields, and `sort` takes index field expressions. They read the order **index**, not the database.

```graphql
{
  salesRepCustomerOrders(
    organizationId: "org-1"          # omit for every served customer
    storeId: "B2B-store"
    cultureName: "en-US"
    filter: "status:\"New\",\"Completed\" createddate:[2026-05-01 TO 2026-05-31]"
    facet: "status organizationname"
    sort: "createdDate:desc"
    first: 10
    after: "0"
  ) {
    totalCount
    items { id number organizationName createdDate status statusDisplayValue total { formattedAmount } }
    term_facets { name terms { term label count } }
  }

  salesRepCustomerOrder(id: "…", cultureName: "en-US") { number status statusDisplayValue items { sku } }
}
```

**`after` is an offset, not an opaque cursor.** `SearchQuery.Map` parses it with `int.TryParse` into `Skip`,
so page by `pageInfo.endCursor` and never by the last `edges { cursor }` — an edge's cursor is that row's own
index, so following it repeats the row, and a non-numeric cursor falls back to `0` and silently restarts the
list. The scope re-check described below shortens a page after load while edge cursors keep counting from the
unfiltered offset; `endCursor` is pure `skip`/`take` arithmetic and stays correct either way.

⚠️ **Requires indexed order search.** `Search:OrderFullTextSearchEnabled` must be `true` and the
`CustomerOrder` index built — the Orders module throws when it is off (it defaults to off). The rule-based
`salesRepOrders` is database-backed and keeps working either way, so a deployment that has not enabled the
flag gets a working dashboard and a failing customer-orders page.

**Every query and mutation on this endpoint re-checks the caller's account, not just their claims.** A token
stays valid for its whole lifetime (30 minutes by default) after the account behind it is locked, deleted or
its password expires, and the membership scoping does not cover that — `OrganizationMembership.IsLocked` is
the membership, not the account. So the three builder roots (`SalesRepQueryBuilder`,
`SalesRepSearchQueryBuilder`, `SalesRepCommandBuilder`) call `EnsureAuthenticatedAsync`, which adds
`IUserManagerCore.CheckCurrentUserState` to the claims check.

A schema builder is constructed once, at schema build time, so **anything a builder needs per request is
resolved from `context.RequestServices`** — via `ResolveFieldContextServiceExtensions.GetRequiredService<T>()`,
the way X-API resolves the mediator — rather than captured in a constructor, where it would come from the root
provider and be held for the application's lifetime. That covers `IUserManagerCore` and `ICurrencyService`; a
builder constructor takes only what the X-API base requires.

Note what this endpoint deliberately does **not** do: it never applies X-Order's
`CanAccessOrderAuthorizationRequirement`. That requirement grants on "you placed this order" or "your contact
belongs to the buying organization", plus an administrator bypass — a rep is none of those for a customer's
order, so it would return nothing. Its handler reads no permission claim either, despite the name, so there is
no X-Order permission to require alongside `sales-rep:access`.

**The index selects the orders; the loaded rows decide which of them the rep may see.** An order's
`OrganizationId` is mutable — `CustomerOrderEntity.Patch` copies it and the orders REST update persists a whole
order — so a document indexed before such a change still matches the old organization's term filter. Both order
surfaces therefore re-apply the scope to the loaded order through `ISalesRepOrderVisibilityService`, which
resolves the served organizations from `ISalesRepOrganizationAccessService` for both the list and the by-id
query — one overridable rule, asked only about the organizations present on the page. The
accepted trade is that `totalCount` stays the index count, so it is an **upper bound** until the reindex and a
page can come back a row short; the facet counts are aggregated on that same index, so they share the same
staleness. User-chosen filters (status, dates, keyword) are *not* re-applied — a stale
document there shows an order the rep is entitled to see, in a list it no longer belongs in, with its current
values; the scope is the only criterion whose staleness would show data that is not theirs.

⚠️ **`facet` is whitelisted to `status` and `organizationname`.** `ApplyMultiSelectFacetSearch` ANDs the whole
search filter onto every aggregation, **minus the child filters whose field name the aggregated field name
starts with** — that subtraction is what lets a facet still count the buckets its own selection excludes. The
rep's scope travels in that same filter, as a term filter on `organizationid` (plus `storeid` when one is
supplied), so aggregating a field whose name *begins with* a scoping field's name strips the scope and counts
across the entire index — `facet:"organizationid"` would enumerate every organization in it. `status` and
`organizationname` begin with neither, so their counts stay inside the rep's book; anything else is dropped
rather than honoured. **A field may be added only if no scoping filter's field name is a prefix of it.**

**How much of each order is loaded follows the selection.** `salesRepCustomerOrders` returns X-Order's full
`CustomerOrderType`, so a caller *may* ask for the whole order graph — but a list that prints a few columns
should not pay for it. `SalesRepCustomerOrderResponseGroupParser` maps the selected fields to a
`CustomerOrderResponseGroup`: the storefront's list selection resolves to `WithPrices`, which the Orders
repository answers with four queries per page instead of up to thirty-three. It reads the paths as the
connection reports them — `items.…` / `edges.node.…` wrap the order, so the same word `items` means the page
in one position and the order's line items in the other.

A field the parser does not recognize — including one another module added to `CustomerOrderType` — resolves
to `Full`, so an unmapped selection over-fetches instead of coming back empty. `items`, `shipments`,
`inPayments`, `orderTotals` and the order's derived money (`subTotalDiscount`, `shippingSubTotal`,
`paymentTaxTotal`, …) are deliberately mapped to `Full` as well: those values are not stored, they are
computed by `DefaultCustomerOrderTotalsCalculator`, and `CustomerOrderService` runs it only when the response
group is *exactly* `Full`. Before adding a field to the map, check it against
`OrderRepository.GetCustomerOrdersByIdsAsync`, `CustomerOrder.ReduceDetails` and
`CustomerOrderService.ProcessModel`.

⚠️ **A narrowed selection answers the money from the stored columns, a Full one recomputes it.** A field that
needs a heavier flag resolves to `Full` outright rather than accumulating into the group, so a narrowed group
is never *exactly* `Full` and the totals calculator never runs on that path. `{ total }` therefore answers
from `CustomerOrder.Total` as stored, while `{ total items { sku } }` — and `salesRepCustomerOrder` — answer
with the value recomputed from the line items. The two agree for every order the platform wrote, because
`CustomerOrderService.SaveChanges` calculates the totals and persists them; they can differ for a row whose
stored totals no longer match its own children. Worth knowing before comparing a list total against a detail
total.

`salesRepCustomerOrder` (the read-only detail) stays on `Full` — the storefront selects nearly the whole
order there, so the mapping would resolve to `Full` anyway.

---

#### Filter rules

Lists and statistics blocks are filtered by a single, optional **named filter rule**, not by raw statuses/types. The storefront reads the selectable rules from a discovery query and sends back one rule `name` in the unified `filter` argument; the server resolves it to the underlying filter — order statuses, a cart type/status set, a customer segment, or a product category — and a rule can be a composite (e.g. a business `"inactive"` → `Cancelled` + `Failed`). Omit `filter` for the baseline set (everything the rep may see, minus soft-deleted/prototype); an unrecognized name fails **closed** (no data), never "return everything". Rule sets are overridable per project.

Four rule domains, each with its own discovery query:

```graphql
{
  # orders list + order statistics (pass the list's own organizationId / period — see the scoping note below)
  salesRepOrderFilterRules(
    storeId: "B2B-store"
    cultureName: "en-US"
    organizationId: "org-1"
    period: { from: "2026-05-01T00:00:00Z", to: "2026-05-31T23:59:59Z" }
  ) { name localizedName }
  # cart / project statistics
  salesRepCartFilterRules(storeId: "B2B-store", cultureName: "en-US") { name localizedName }
  # customers list + "my customers" counts (customer segments; a single "All" baseline by default)
  salesRepCustomerFilterRules(storeId: "B2B-store", cultureName: "en-US") { name localizedName }
  # top sellers list (category badges; the top-level categories the rep actually sold into — same scoping args)
  salesRepTopSellerFilterRules(
    storeId: "B2B-store"
    cultureName: "en-US"
    organizationId: "org-1"
    period: { from: "2026-05-01T00:00:00Z", to: "2026-05-31T23:59:59Z" }
  ) { name localizedName }
}
```

Both default rule sets are derived from the data, so a rule is offered only when selecting it can return something:

- **Order statuses** are the statuses the caller's own orders **actually use** (a `DISTINCT` over `CustomerOrder`, cached for `SalesRep.Statistics.OrderCacheExpirationMinutes`, the order-statistics TTL), not the configured `Order.Status` dictionary. A status that arrives with an order from outside the platform — an ERP/3rd-party sync — is therefore filterable immediately; a status none of those orders carry is not offered at all. The dictionary still supplies the curated ordering and the localized labels; statuses missing from it follow, alphabetically, labeled with the raw status. Override `ISalesRepOrderStatusService` to change what counts as the in-use vocabulary.
- **Top-seller category badges** are the top-level active categories the caller **actually sold into**, resolved *category-first*: `DISTINCT OrderLineItem.CategoryId` over the sales in scope (`ISalesRepTopSellerService.GetSoldCategoryIdsAsync`, cached), then each of those categories mapped to its top-level ancestor via its **outline for the store's catalog** (`ICategoryService` with `WithOutlines`) — which is what makes it work for a *virtual* store catalog, where a linked physical category carries an outline like `store-catalog/top-level/category`. Selecting a badge sets `CategoryIds` on the ranking criteria, so the filter is a plain database predicate.
  - This is deliberately keyed on **categories, not products**: cardinality is bounded by the catalog structure (tens to hundreds), never by how many products have ever been sold, and no product-id list is carried into a search. A line item with no category (a product filed directly under a catalog root) belongs to no top-level category and is simply not represented — the same outcome either way.
  - The category comes from the **line item's own snapshot**, taken when the order was placed — the same value `SalesRepTopSeller.categoryId` exposes per row — so the filter agrees with what the list displays even if a product is re-categorized later.

**Scope is the point of both.** A data-derived vocabulary is built within the *same scope the list will search*, so a selectable rule can never come back empty:

| Scope dimension | Where it comes from | Effect |
|---|---|---|
| Served organizations | membership (the authorization gate already resolves them) | never offers rules backed by another rep's or an unserved organization's records |
| One customer | `organizationId` argument — pass the same one the list uses | on a customer page the vocabulary is that customer's |
| Creator | the calling rep | matches the lists, which only show what the rep created |
| Period | `period` argument — pass the same one the list uses | with a window selected, only statuses/categories present in it are offered |

Resolvers receive all of it as a `SalesRepFilterRuleContext`, which is also what a project override gets. On the **apply** path the context is rebuilt from the reader's own criteria, so what was offered is exactly what resolves. Because the vocabulary shifts with the scope, a storefront that keeps a selection must drop it when it stops being offered (the theme's rule-chips component does this once the refetch settles) — otherwise a filter stays applied with no chip showing it.

---

#### Sort rules

The orders, customers and top-sellers lists are ordered by a single, optional **named sort rule** — a *separate axis* from the filter rules above (a filter chooses *which* records, a sort chooses their *order*), so the two are never crossed into one combinatorial list. The storefront reads the selectable orderings from a discovery query and sends back one rule `name` in the built-in `sort` argument (optionally with a `:asc`/`:desc` direction suffix — see below); the server maps it to the actual ordering. Omit `sort` (or send an unknown name) and the domain's **default** ordering applies — a sort only reorders, so unlike a filter it never fails closed. `customerSalesReps` is exempt (a plain list). Rule sets are overridable per project.

```graphql
{
  # orders list — default "recent" (newest first, one-way); also "total" (biggest first, "total:asc" for smallest)
  salesRepOrderSortRules(storeId: "B2B-store", cultureName: "en-US") { name localizedName }
  # customers list — default "my-last-orders"; also "ytd-purchases" and "name"
  salesRepCustomerSortRules(storeId: "B2B-store", cultureName: "en-US") { name localizedName }
  # top sellers list — default "by-units"; also "by-revenue"
  salesRepTopSellerSortRules(storeId: "B2B-store", cultureName: "en-US") { name localizedName }
}
```

The customers list's `my-last-orders` and `ytd-purchases` orderings are **order-derived** — they can't be expressed as a member column, so the server ranks the served organizations by the rep's own per-organization order aggregate (creator-scoped, the same data-isolation rule) and pages the result; `name` is a plain member-column sort.

Every `sort` argument accepts an optional X-Order-style **direction suffix** — `"<ruleName>:asc"` or `"<ruleName>:desc"`. Omit it for the rule's *natural* direction; add it to reverse a rule **where reversing is meaningful**. On the customers list all three rules are reversible (`name:desc` for Z→A, `ytd-purchases:asc` for smallest-first); on the orders list `total` is reversible (`total:asc` = smallest first) while `recent` is one-way; the top-seller rules are one-way. A direction a rule does **not** support (e.g. `recent:asc`, `by-units:asc`) is **rejected with an error** rather than silently ignored — whereas an unknown *rule name* still falls back to the default ordering (a sort never fails closed on the name, only on an unsupported direction). The customers-list direction applies uniformly to the member-column sort and the order-derived rankings:

```graphql
{
  salesRepCustomers(sort: "name:desc") { items { organizationName } }   # names Z→A
}
```

---

#### Order statistics

Aggregated order purchases for the rep — omit `organizationId` for the cross-customer dashboard, or pass it to scope to one customer. Request any number of **aliased** `period(from, to)` blocks and `comparison(current, previous)` blocks in one query; a per-request loader coalesces them, so a range used by both a period and a comparison is aggregated once. Money fields expose `amount` + `formattedAmount`; each block takes an optional `filter` (see above). Both `period` bounds are **inclusive** and compared as UTC instants — the caller sends the time component (and any local→UTC conversion, exactly as the storefront's own orders date filter does); there is no server-side date truncation. Because both bounds are inclusive, the caller defines the exact window — windows may be disjoint, adjacent, or intentionally overlapping (e.g. a sub-period compared against the period that contains it). The examples use inclusive end-of-period bounds (`…T23:59:59Z`) so a `comparison`'s current/previous windows never share an endpoint.

```graphql
{
  salesRepCustomerOrderStatistics(organizationId: "7b8c...", currencyCode: "USD", cultureName: "en-US") {
    currencyCode
    ytd: period(from: "2026-01-01T00:00:00Z", to: "2026-12-31T23:59:59Z") {
      total { amount formattedAmount }
      count
      average { amount formattedAmount }
      lastOrderDate
    }
    sinceDate: period {   # omit both bounds → all-time; firstOrderDate is the "customer since" date
      firstOrderDate
      lastOrderDate
    }
    newOrders: period(from: "2026-01-01T00:00:00Z", to: "2026-12-31T23:59:59Z", filter: "New") {
      total { amount }
      count
    }
    ytdVsLastYear: comparison(
      current:  { from: "2026-01-01T00:00:00Z", to: "2026-12-31T23:59:59Z" }
      previous: { from: "2025-01-01T00:00:00Z", to: "2025-12-31T23:59:59Z" }
    ) {
      totalChange { amount formattedAmount }
      totalChangePercent
      countChange
      countChangePercent
    }
  }
}
```

---

#### Cart / project statistics

Cart/project figures for the dashboard *Active carts* card. **Every figure is aggregated from the `CartLineItem` rows** — the carts only scope them. `selectedItemQuantity` is the primary metric (summed quantity of the lines the customer selected for checkout), `unselectedItemQuantity` the parked remainder; `count` / `total` / `average` are the cart-level figures on top. `filter` is a cart *kind*; the built-in default is `"active-carts"` — carts **named `"default"`**, i.e. the storefront cart. That is an *include*-list, not an exclude-list: wishlists, saved-for-later and any cart kind a custom project introduces are `Cart` rows too, but they carry their own list names, so a new kind stays out of the metrics without a code change here.

```graphql
{
  salesRepCustomerCartStatistics(currencyCode: "USD", cultureName: "en-US") {
    activeCarts: period(filter: "active-carts") {          # omit both bounds → what is in the carts right now
      selectedItemQuantity
      unselectedItemQuantity
      count                                                # distinct carts contributing to total
      total { amount formattedAmount }                     # goods subtotal of the lines picked for checkout
      average { amount }                                   # total / count
    }
    itemsThisWeek: period(from: "2026-07-27T00:00:00Z", to: "2026-08-02T23:59:59Z", filter: "active-carts") {
      selectedItemQuantity
    }
    weekVsAll: comparison(                                 # e.g. this week's items against the lifetime figure
      current:  { from: "2026-07-27T00:00:00Z", to: "2026-08-02T23:59:59Z" }
      previous: { from: "2019-01-01T00:00:00Z", to: "2026-08-02T23:59:59Z" }
      filter: "active-carts"
    ) {
      selectedItemQuantityChange
      selectedItemQuantityChangePercent
      totalChange { amount }
    }
  }
}
```

⚠️ Every figure is **scoped to the requested currency**, not folded across currencies. The storefront keeps one cart per currency and mirrors the same contents into each on a switch (`ChangeCartCurrencyCommandHandler` copies the lines and leaves both rows), so summing every currency would report one cart as many. The filter is on the cart, so it bounds the item quantities too — a quantity needs no exchange rate, but the other currency's cart is a mirror of the same intent. Counting only the requested currency also matches what a rep sees when they open that customer's cart. Orders are different — an order is settled in the currency it was placed in — so order statistics still fold and convert. A line item in an unconfigured currency *inside* an in-scope cart is the one case the fold still excludes, and `warning` names it.

⚠️ The range bounds each **line item's modified date**, never the cart's own dates — so a cart opened months ago still reports the items touched inside the range (that is what makes `itemsThisWeek` above "this week's items", not "this week's carts"). For the same reason a cart holding no line items is inert whatever its denormalized `Cart.LineItemsCount` says.

Two things to know about the money figures:

- **Each figure family is aggregated only when selected.** The resolver maps the selection to a `CartStatisticsResponseGroup` (`ItemQuantities` | `CartFigures`) and the service gates each scan on it, so a quantities-only selection is one grouped scan and a `count`/`total`/`average`-only selection skips the quantities scan entirely. The mapping reads field *names*, so aliases, fragments and `@skip`/`@include` are all honoured, and a `comparison` asks for a family when it selects one of that family's deltas — a money delta needs the money on both sides. The response group rides on the criteria, hence on the cache key and on the request's DataLoader bucket key, so a lean result can never answer a request that wants more: two selections over one range simply become two buckets when their response groups differ. A criteria built directly (a custom project calling the service) defaults to `Full`.
- **`total` is the goods subtotal, not the cart's grand total**: list price less line discount, over the lines selected for checkout with gifts excluded (mirroring `DefaultShoppingCartTotalsCalculator`), a sub-unit quantity billed as one. Shipping, taxes, fees and cart-level discounts are *not* included — they do not live on `CartLineItem`. `count` is the carts behind that sum, so `average` is exactly `total ÷ count`; a cart whose lines are all parked reports quantities but does not count. And since it reads the persisted line prices, which the platform only refreshes on a full-cart operation, a cart built by light add-to-cart calls can still report `0`.

> 🛠 When extending this: the money is multiplied **in memory**, over one row per (currency, unit price, line discount) — the cart is deliberately not in that grouping key, so the row count is bounded by the distinct prices rather than by the line items. PostgreSQL maps the price columns to `money`, which has no `money * money` operator, and the decimal cast that fixes it is not translated by SQLite, so no LINQ expression can multiply a price by a quantity on every provider; the top-seller revenue ranking works around the same constraint the same way. `count` is therefore its own scalar `COUNT(DISTINCT cart)` over the convertible currencies at once — counted per currency and summed, a cart holding lines in two currencies would count twice.

---

#### My customers

Customer counters for the dashboard *My Customers* card — how many customers the rep serves, how many ordered in a period, and how many are new in it (with optional period-over-period comparison). Each `period`/`comparison` also takes an optional `filter` — a customer segment from `salesRepCustomerFilterRules` (a single *All* baseline by default):

```graphql
{
  salesRepCustomerCounts {
    assignedCustomers
    thisMonth: period(from: "2026-05-01T00:00:00Z", to: "2026-05-31T23:59:59Z") {
      orderingCustomers
      newCustomers
    }
    monthOverMonth: comparison(
      current:  { from: "2026-05-01T00:00:00Z", to: "2026-05-31T23:59:59Z" }
      previous: { from: "2026-04-01T00:00:00Z", to: "2026-04-30T23:59:59Z" }
    ) {
      orderingCustomersChange
      orderingCustomersChangePercent
      newCustomersChange
    }
  }
}
```

---

#### Top sellers

The rep's top-selling products (dashboard *Top Sellers*, and per-customer when an `organizationId` is passed). Ranked over an optional `period` by a **sort rule** (`salesRepTopSellerSortRules`; default `by-units`, or `by-revenue`), returning the top `take` (default 5, max 10). An optional category `filter` (a `salesRepTopSellerFilterRules` name — a top-level category) restricts the ranking to that category's subtree. Each row's name/sku/image/category come straight from the order line-item snapshot (no catalog read); `revenue` is Money.

```graphql
{
  salesRepTopSellers(
    storeId: "B2B-store"
    sort: "by-units"
    period: { from: "2026-01-01T00:00:00Z", to: "2026-12-31T23:59:59Z" }
    take: 5
    cultureName: "en-US"
    # optional: organizationId (scope to one customer); filter: "<category id>" (restrict to a category subtree)
  ) {
    rank
    productId
    name
    sku
    imageUrl
    units
    revenue { amount formattedAmount currency { code } }
  }
}
```

#### Documents library

The shared documents library (gated by `sales-rep-documents:read`). `after` is the offset cursor; the default sort is pinned-first then newest (`isPinned:desc;createdDate:desc`); `pinned: true` returns only the pinned document:

```graphql
{
  salesRepDocuments(first: 20, after: "0", keyword: "catalog", category: "Catalogs", sort: "name:asc") {
    totalCount
    pageInfo { hasNextPage endCursor }
    items {
      id name displayName category contentType size
      createdDate modifiedDate url summary pageCount previewUrl isPinned
    }
  }

  salesRepDocument(id: "…") { id displayName url isPinned }   # null when missing / not a library entry

  # Counts computed over the keyword-filtered set; zero-count categories omitted.
  salesRepDocumentCategories(keyword: "catalog") { name count }
}
```

The keyword matches the **display name** (the raw file name is internal), and `url` is the authorized file-experience-api download endpoint (`/api/files/{id}`) — never a raw blob URL. The listing is **metadata-authoritative**: `totalCount` always matches the returned rows. A document whose file record is missing (out-of-band corruption — raw SQL, a mid-cascade failure) still lists with its metadata fields; the file-derived fields (`name`, `contentType`, `size`) degrade to null, while `url` stays resolvable (it is deterministic) — attempting the download yields the server's 404, uniformly with every other corruption class, and the document stays visible and deletable.

#### Activity feed

A merged, categorized feed of what the rep's customers did. `organizationId` omitted covers every customer they serve ("my activity"); `categories` filters the **rows** while `categoryCounts` keeps reporting every category, so selecting a tab never blanks the others' badges.

```graphql
{
  salesRepActivities(
    storeId: "B2B-store"
    # optional: organizationId (one customer), categories: ["searches"], period: { from, to }
    take: 20
    skip: 0
    cultureName: "en-US"
  ) {
    totalCount                                 # rows in the requested categories — drives the pager
    categoryCounts { category count }          # every category, in events; only fetched when selected
    items {
      category                                 # orders | customers | searches | productViews | logins
      type                                     # orderPlaced | customerAssigned | search | productView | login
      occurredAt precision                     # precision: exact | hour (hour = UTC bucket start)
      count                                    # >1 when an analytics hour-bucket aggregates repeats
      organizationId organizationName
      orderId orderNumber orderStatus orderStatusDisplayValue
      orderTotal { amount formattedAmount }
      searchTerm
      productId productCode productName productImageUrl
    }
  }
}
```

`take` defaults to 20 and caps at 50; `take: 0` returns counters only. The feed **pages 500 rows deep**: a merged page can only be sliced from the top (`skip + take`) rows of every requested category, so `MaxSkip` caps what one request can cost (worst case ~3,000 rows for the five-category "All" view at a full page). Past the window the query returns **no rows** rather than repeating the window's last page, while the counters keep describing the whole set. Within the window a single fetched category pages natively and costs the same at any depth; the `MaxSkip` cap itself is checked before that distinction, so it applies to a single-category request too.

#### Customer insights

Ranked lists over tracked activity, for one customer or aggregated across all of them:

```graphql
{
  salesRepCustomerInsights(storeId: "B2B-store" /*, organizationId, period */) {
    searchTerms(take: 5, sort: "count") { term count lastSearchedDate }
    browsedProducts(take: 5, sort: "count") { productId name sku imageUrl viewCount lastViewedDate }
  }

  # Compact per-customer card: platform facts + analytics facts in one payload.
  salesRepCustomerActivitySummary(organizationId: "…", storeId: "B2B-store" /*, period */) {
    createdOn                                  # from the database, not GA
    lastWebLogin visitsCount
    lastSearchTerm lastSearchedDate
    lastViewedProduct { code productId name imageUrl } lastViewedDate
    isAnalyticsAvailable                       # the availability signal for the UI
  }
}
```

`sort` is `"count"` (top, the default) or `"date"` (most recent); `take` defaults to 5 and clamps to 1..20. Under `sort: "count"` the date fields are **null** — a ranked total has no single time. On the summary, `lastSearchedDate` and `lastViewedDate` date the row the term and the product come from: the newest one that carries the dimension. When analytics is unavailable these fields return `null` / zero rather than an error, and `isAnalyticsAvailable` is how a UI renders that state; see [Google Analytics-based metrics](#google-analytics-based-metrics) for the source and its caveats.

#### Tasks

The rep's own tasks, stored by **`VirtoCommerce.TaskManagement`** — an **optional** dependency. With that module
absent or disabled every read below answers empty and every mutation errors cleanly, so the storefront can hide
the feature without the API changing shape.
Its `.Core` assembly ships in this module's package (`module.keep`), so a platform without TaskManagement still
starts this one.

Ownership is the whole security boundary: a task is the caller's when `WorkTask.ResponsibleId` equals their
**contact id**, taken from the `memberId` claim. There is no organization scoping — a task belongs to a person,
not to a customer — and no dedicated permission beyond being a sales rep.

```graphql
{
  # `today` is the START OF THE CALLER'S DAY as an instant (e.g. 2026-05-28T05:00:00Z for a UTC-5 viewer).
  # It decides where "upcoming" ends and "overdue" begins. Send the SAME value used to render the status,
  # or a task can sit in one tab and read as another. Defaults to the start of the current UTC day, which for a
  # viewer west of UTC is TOMORROW for part of their day - omitting it shifts the split, it does not disable it.
  # `period` is a due-date window (a calendar month, or one day); it INTERSECTS with `filter` rather than
  # replacing it, so "this month" + "overdue" composes.
  # `storeId` narrows to the tasks stamped with that store (the creating rep's account store); omit for all.
  # `keyword` matches the name or the notes (`description`), case-sensitive on PostgreSQL (the collation decides).
  # `customerIds` and `priorities` intersect as well, each matching ANY of its values: the customers the tasks are
  # linked to (only customers the caller serves count, so none served returns nothing), and priority names in any case
  # (an unrecognized name returns nothing rather than the unfiltered list).
  salesRepTasks(
    first: 20, after: "0", keyword: "contract", sort: "due-date",
    filter: "overdue", today: "2026-05-28T05:00:00Z", storeId: "B2B-store",
    period: { from: "2026-05-01T05:00:00Z", to: "2026-06-01T04:59:59Z" },
    customerIds: ["7b8c..."], priorities: ["High", "Highest"]
  ) {
    totalCount
    pageInfo { hasNextPage endCursor }
    items { id name description type priority dueDate isActive completed createdDate modifiedDate customerId customerName }
  }

  salesRepTask(id: "…") { id name dueDate }   # null when missing OR not the caller's — existence never leaks

  salesRepTaskFilterRules { name localizedName }                                  # upcoming / overdue / completed
  salesRepTaskSortRules { name localizedName defaultDirection supportsDirection } # due-date / recent / name
  salesRepTaskTypes                                                               # the TaskManagement.TaskTypes dictionary (advisory: `type` is free text); includes "Call" unless forced by configuration
}
```

⚠️ **There is no status field, and no counts query — by design.**

*Status* is derived, never stored. `WorkTask.Status` exists as a column — task-management persists and indexes it
— but no service or search criteria there reads it, so this API neither sets nor exposes it. Read `isActive`,
`completed` and `dueDate` instead: still open and due before the start of the viewer's today = **overdue**; still
open otherwise = **upcoming**; `completed: true` = **done**; closed without completing = **canceled**. A task due
at exactly 00:00 today is upcoming, not overdue.

*Counts* for tab badges need no dedicated field — alias the same query, which costs one round trip:

```graphql
query Counts($today: DateTime!) {
  all:       salesRepTasks(first: 0) { totalCount }
  upcoming:  salesRepTasks(first: 0, filter: "upcoming",  today: $today) { totalCount }
  overdue:   salesRepTasks(first: 0, filter: "overdue",   today: $today) { totalCount }
  completed: salesRepTasks(first: 0, filter: "completed", today: $today) { totalCount }
}
```

⚠️ **The three tabs do not add up to `all`, and that is not a rounding error.** Two shapes match no rule:
a task with **no due date**, and a **canceled** one (closed without completing). Neither is reachable through this
API — `createSalesRepTask` requires a due date and nothing here cancels — so they only arrive from the admin UI,
the REST API or a task-management workflow, assigned to the same contact. They stay in the unfiltered list, because
they are still the rep's work; they just have no tab. A canceled task's **status is fixed** here:
`changeSalesRepTaskStatus` refuses it rather than reopening it or recording it as done, because nothing in this
API could cancel it again. It stays editable and deletable like any other task — only the completion toggle is
refused, and the storefront renders that checkbox disabled. Render `all` as its own tab rather than as the sum, or drop
the count and show the list. A dedicated "no due date" tab is **not implementable today**: `WorkTaskSearchCriteria`
bounds the due date with `>=` / `<=` (which drop NULLs) and offers no way to say "is null", so it would need a new
flag in `VirtoCommerce.TaskManagement` first.

⚠️ **On the storefront, only the Tasks page with no day and no status picked lists them.** `salesRepTasks` with
neither `filter` nor `period` returns a dateless task, and that is what the page asks for once the rep clears the
day. A picked day sends a `period`, whose `>=` / `<=` bounds drop NULLs, and a status sends a `filter`; the calendar
marks no day for a dateless task, and the dashboard widget lists one day. The storefront cannot create these, and they
are managed where they come from — the admin Tasks screen.

🛠 **Extenders:** `SalesRepTaskHandlerBase.GetVisibleResponsibleIdsAsync` is the seam for widening whose tasks a
caller may see and change — today always their own. Override it (e.g. a team lead seeing their reps') and every
read, and every mutation of an existing task, follows with no call site to change. **Creation is not part of the
seam** — it stamps the caller directly, so it can only ever produce a task they own; creating on someone's behalf
needs its own change. Returning an empty list means "nothing", never "everything".

#### Promotion coupons

The coupons a rep can hand to any customer of the store, read from **`VirtoCommerce.Marketing`** — an **optional**
dependency. With that module absent or disabled the query answers empty. The caller must be a sales rep allowed in
`storeId`; an empty `storeId` is refused rather than read as "every store".

The set is xAPI `promotionCoupons`' (active public promotions of the store with one shared code), minus what a
customer could not redeem today:

- expired coupons;
- used-up coupons. The uses are counted the way checkout counts them, not taken from the cached coupon, whose
  `totalUsesCount` is not refreshed when a coupon is used;
- coupons registered to a contact or organization: checkout accepts those only from that member, and the list isn't
  scoped to one customer.

Ordered by `endDate`, soonest first. `endDate` is when the coupon stops working: the earlier of the coupon's own
expiration and the promotion's end.

```graphql
{
  # `cultureName` localizes the promotion's name, label and description; omit it for the invariant values.
  salesRepCoupons(storeId: "B2B-store", cultureName: "en-US", first: 20, after: "0") {
    totalCount
    items {
      id couponCode promotionId name label description
      startDate endDate promotionEndDate expirationDate
      maxUsesNumber maxUsesPerUser totalUsesCount
    }
  }
}
```

### Mutation

Send a communication — a storefront push notification and/or an email — to the members of one or more customer organizations the rep serves (the "My customers" contact action and its multi-select "Send message" popup):

```graphql
mutation {
  sendCustomerCommunication(command: {
    organizationIds: ["7b8c...", "9d0e..."]
    sendPush: true
    sendEmail: true
    title: "New products available"
    message: "I've shared a new product list with your team: https://store.example.com/lists/new"
    storeId: "B2B-store"
    cultureName: "en-US"
  }) {
    succeeded
    pushSent
    emailSent
    warnings
  }
}
```

The mutation returns a **result** describing each channel's outcome, so a partial success (one channel delivered, the other could not) is visible to the storefront:

| Field | Meaning |
|-------|---------|
| `succeeded` | `true` when at least one requested channel was accepted for delivery (`pushSent || emailSent`). |
| `pushSent` / `emailSent` | Per-channel delivery outcome. Each channel is attempted **independently** — one failing never blocks the other. |
| `warnings` | Stable string codes explaining any channel that did not deliver (empty on full success). |

The request itself is rejected with a GraphQL error only when it is **malformed or not allowed**: not authenticated, `message` missing or over 1000 characters, `title` over 128 characters, no organization given, no channel selected, or the rep does not serve **every** listed organization (`Access denied.`). Everything else is reported through `warnings`:

| Warning code | Channel | When |
|--------------|---------|------|
| `NoRecipients` | — | The organizations have no members to notify (the rep is excluded from their own send). |
| `EmailUnavailable` | email | The store's email is not configured — no `SalesRepMessageEmailNotification` template, or the store has no sender address. |
| `EmailStoreAccessDenied` | email | The `storeId` is not the caller's own store (nor one of its trusted groups). Email uses the store's template and sender address, so it is scoped to the caller's store; push is store-agnostic and unaffected. |
| `EmailNoRecipients` | email | Recipients exist, but none has an email address. |
| `EmailSendFailed` | email | The email could not be scheduled (transient). |
| `PushSendFailed` | push | The push could not be saved (transient). |

Codes are plain strings (see `ModuleConstants.Communication.Warnings`) — not an enum — so a downstream project can contribute its own codes; the storefront maps each to a localized message.

Recipients are resolved **once** across all `organizationIds` — a member of several of them receives the message once — and fed to both channels, so the audience is identical regardless of which channels are selected. The legacy single `organizationId` is still accepted and counts as one more organization; at most 1000 organizations may be targeted by one call. The default policy targets **every member of the organization**; it is a pluggable seam (`ISalesRepRecipientResolver`) a project can replace — for example with the bundled primary-contact-only policy — via a later DI registration. Delivery still depends on what each channel needs: push reaches members with a storefront login account, email reaches members with an email address. The email renders the store-scoped `SalesRepMessageEmailNotification` template (localized by `cultureName`); `message` is required (max 1000 characters) and may contain a URL; `title` is optional (max 128 characters).

All statistics and rankings obey the same **data-isolation rule** as the rest of the module: they count only the data the calling rep *created* (their own orders/carts), within the organizations they serve — never another rep's or employee's data.

Task writes. The responsible contact, its organization and the store are stamped **server-side** from the caller
(the store is the rep's own account store) — none of the three is an input field, so a client-supplied owner is
never honoured, and `updateSalesRepTask` / `changeSalesRepTaskStatus` / `deleteSalesRepTask` re-check ownership
against the stored `ResponsibleId` on every call:

```graphql
mutation {
  createSalesRepTask(command: {
    name: "Renew Cabin Co. contract"
    dueDate: "2026-09-04T09:00:00Z"     # required on CREATE (by validation, not by the type)
    priority: "High"                     # Lowest | Low | Normal | High | Highest; defaults to Normal.
                                         # An unknown value is an error, never a silent default - numeric
                                         # strings included, so "999" is rejected rather than stored.
    type: "Customer Support"             # free text; salesRepTaskTypes is the suggested vocabulary, not a constraint
    description: "Escalate to regional manager."
    customerId: "7b8c..."                # optional: one of the caller's customers (an organization id)
  }) { id name priority dueDate isActive completed customerId customerName }

  # REPLACES the task, so send the whole record back - an omitted field is cleared, like null or "".
  # Accepts exactly what the read returns, nulls included, so a dateless task can be written back unchanged.
  updateSalesRepTask(command: {
    id: "…", name: "…", dueDate: "…", description: "…", type: "…", priority: "…", customerId: "…"
  }) { id name description type priority dueDate customerId }

  # completed: true finishes the task, false reopens it.
  changeSalesRepTaskStatus(command: { id: "…", completed: true }) { id isActive completed }

  deleteSalesRepTask(command: { id: "…" })
}
```

`name` is required and capped at **256** characters; `type` at **128** (both mirror the storage columns, and both
are rejected with an error rather than truncated). `description` has no limit — that column is unbounded. Nothing is
required at the database level, so every one of these is a *validation* rule, stated where it can say so.

⚠️ `updateSalesRepTask` **replaces, it does not patch** — an omitted field is *cleared*, exactly like an explicit
`null` or `""`. So send the whole record back, which is what the shared shape is for: **create, read and update
carry the same six editable fields with the same nullability**, so whatever `salesRepTask` returns, both inputs
accept. Every column behind them is nullable, so the read is the reference; a non-null input would be an invention
that made a task with no description — or no due date — impossible to write back.

`name` is the one exception, required on both inputs because the read never returns it null. And `dueDate` is
**required on create only**, enforced in validation rather than by the type: a task with no due date lands in no tab
and on no calendar day, so a rep must not create one — but one that arrives from the admin UI still has to be
editable.

⚠️ The task's **store is stamped from the rep's own account**, never from input — `createSalesRepTask` has no
`storeId` field and `updateSalesRepTask` never changes it. A rep whose account is **not** store-bound
(`SalesRepDetails.StoreId` is optional) therefore creates tasks with **no** store, which a `storeId`-filtered
read cannot return. Supported configuration rather than a fault — the storefront never sends `storeId`.

**The customer link.** `customerId` links a task to one of the caller's customers. It is checked against
the organizations they serve — one they do not serve fails with `Customer not found.`, exactly like an unknown id —
and stored in task-management's generic object link (`ObjectType = "SalesRepCustomer"`, `ObjectId` = the organization
id), so there is no new column. `customerId` and `customerName` read back only while the caller still serves that
customer; a task outlives the membership that let the rep link it, and so does the link: writing back the null such a
task reads keeps it, while another customer replaces it. A task linked to something else (any other `ObjectType`,
or an `ObjectId` without one; e.g. a workflow task about an order) keeps that link: it reads with no customer, an edit
leaves the link alone, and setting a customer on it is refused.

A **call** is a task of type `Call` — what the storefront's "Schedule call" writes, and how it knows to show a time of
day as well. Without TaskManagement, "Schedule call" stays on the customer page but disabled, like the
page's other unavailable quick actions. The popup's customer picker offers the rep's first 1000 customers by name, the
list-sharing picker's list, filtered in the browser: a rep who serves more cannot pick the rest there until the picker
searches on the server (VCST-5923). "Schedule call" on a customer's page fills in that customer whatever the count,
and an edit keeps the customer already linked. So that admins can pick and filter it, the module keeps `Call` in the
`TaskManagement.TaskTypes` dictionary, which the platform serves from ONE of two lists: the built-in one until an
admin first saves the dictionary, the saved one after that. At startup the module adds `Call` to the built-in list
and, if a saved list exists without it, to the saved list — it never saves the built-in list itself, which would
freeze it. A list forced through configuration is left alone (with a warning in the log). An admin who removes `Call`
gets it back on the next restart; existing calls keep their type either way.

A new call can also go to the rep's own calendar, as the rep ticks it in the popup: Google Calendar opens its
new-event page filled in, and Apple Calendar gets an `.ics` file, which Outlook opens too. The event is titled with the
call and its customer, lasts 30 minutes, and carries the notes. Both are copies made once, on creation, entirely in the
browser: the storefront cannot reach them afterwards, so editing a call offers neither, and a later change is made in
the calendar by hand.

⚠️ Completion deliberately does **not** call `IWorkTaskService.FinishAsync`: that method publishes
`WorkTaskCanceledEvent` even when completing, and cannot reopen. Both directions go through a plain save so the
two transitions stay symmetric.

## Google Analytics-based metrics

Some metrics are **not** computed from platform data — they are read from **Google Analytics 4** (Data API `runReport`) through the `IAnalyticsService` abstraction of the optional [VirtoCommerce.GoogleEcommerceAnalytics](https://github.com/VirtoCommerce/vc-module-google-ecommerce-analytics) module. When analytics is unavailable — the module absent, the store unconfigured, or a read that failed — these fields return `null` / zero / empty and **`isAnalyticsAvailable` is `false`**, never an error. One flag covers all three on purpose: a rep can do nothing different about any of them, and the cause belongs in the server log and the diagnostics endpoint, not on a rep's screen. A null `salesRepCustomerInsights` means something else entirely — the caller may not see that customer.

The storefront hub goes one step further when the analytics module is **absent or disabled**: it leaves its GA-based parts out (the tracked tabs and the customer activity widget) instead of showing them unavailable, and asks no GA-backed question. The module's `.Core` assembly ships in this module's package (`module.keep`), so a platform without the analytics module still starts this one.

> **Why `lastWebLogin` comes from GA and not from the platform.** `ApplicationUser.LastLoginDate` carries the exact instant, and this module already loads `ApplicationUser` for the store claim — so reading the login date from GA costs precision (an hour bucket) and freshness (GA's 24–48 hour processing lag). It is deliberate: this wave is about what GA can answer, and taking `visitsCount` from GA while taking the login date from the database would split one card across two sources with two different freshness guarantees, where the stale half is invisible. If the exactness matters more than the consistency, moving this one field to `LastLoginDate` is a small, self-contained change.

| Metric (GraphQL field) | GA4 source | Notes |
|---|---|---|
| `salesRepActivities` → category `searches` rows | event `search`; dimension `searchTerm`; metric `eventCount` | one row per search term per hour bucket. Only `search` is counted, as in the insights list below — the storefront also fires `view_search_results` for the same journey, and GA returns a row per event name, so asking for both would show one search twice |
| `salesRepActivities` → category `productViews` rows | event `view_item`; dimensions `itemId`, `itemName`; metric `itemsViewed` | `itemId` holds the product **code**, resolved server-side to a catalog product |
| `salesRepActivities` → category `logins` rows | event `login`; metric `eventCount` | |
| `salesRepCustomerActivitySummary.visitsCount` | event `login`; metric `eventCount` over the period | a proxy for "number of visits"; only tracked sign-ins count |
| `salesRepCustomerActivitySummary.lastWebLogin` | event `login`; latest `dateHour` bucket | hour precision |
| `salesRepCustomerActivitySummary.lastSearchTerm`, `lastSearchedDate` | events `search`, `view_search_results`; latest `dateHour` bucket with a `searchTerm` | the date is that bucket's start; either event names the term, and only the latest is kept, so nothing double-counts |
| `salesRepCustomerActivitySummary.lastViewedProduct`, `lastViewedDate` | event `view_item`; latest `dateHour` bucket with an `itemId` | code resolved to product id/name/image; the date is that bucket's start |
| `salesRepCustomerInsights.searchTerms` (term, count, lastSearchedDate) | event `search`; dimension `searchTerm`; metric `eventCount` | `sort: "count"` = GA-aggregated top; `sort: "date"` = per-hour rows aggregated per term. Only `search` is counted — `view_search_results` describes the same user action and would double-count |
| `salesRepCustomerInsights.browsedProducts` (viewCount, lastViewedDate) | event `view_item`; dimensions `itemId`, `itemName`; metric `itemsViewed` | same sort semantics; an unresolvable code keeps its `sku` and reports a null `productId` |

(`salesRepCustomerActivitySummary.createdOn` and the `orders`/`customers` activity categories come from platform data, not GA.)

Every rep-facing GA query is constrained by three **user-scoped custom dimensions** the storefront sends with each event (they must be registered in GA4 Admin): `customUser:organization_id` limited to the organizations the calling rep serves (server-side — the data-isolation rule applies to GA reads too); `customUser:session_kind = "self"`, so activity a rep generates while impersonating a customer is never shown as the customer's own; and `customUser:is_sales_rep = "false"`, because a rep is a member of every organization they serve, so the rep's own storefront browsing — searches, product views, sign-ins — carries that organization just like a customer's and would otherwise be reported as the customer's activity. Every reader takes these filters from one service, `ISalesRepAnalyticsScope`: override it once — to add a required filter, say — and every read follows, the diagnostics probe included.

> The **diagnostics** endpoint below is the deliberate exception: it is an operator probe of a store's wiring, so its reads are store-wide and not narrowed to any rep's organizations. It returns row *counts* only, never row content, and it is gated on `sales-rep:diagnostics` — a back-office permission that no rep-facing screen requires.

What the module adds on top of the raw source:

* **Product codes are resolved within the store's catalog.** Analytics carries a product *code*; a code is unique
  inside a catalog but not across them. A store on a physical catalog narrows the lookup to it. A store on a
  **virtual** catalog (the usual B2B setup) cannot — a virtual catalog links products in rather than holding them —
  so the lookup spans every catalog, and a code matched in several is settled by what the store shows: the one
  product linked into the store's catalog wins. Without a `storeId` there is nothing to narrow or settle by: a code
  carried by **more than one catalog resolves to nothing** rather than to whichever product came back first — but a
  code carried by exactly one catalog resolves to it, so pass a `storeId` whenever the caller knows one. An
  unresolved code — unknown, or still ambiguous — keeps the name analytics tracked and reports a null `productId`.
* **Badges count events; the pager counts rows.** One analytics row is one (hour bucket x dimension tuple), and its
  `count` field says how many events it aggregates. `categoryCounts` report events — three sign-ins in one hour are
  three, as `visitsCount` counts them — while `totalCount` reports rows, which is what a page holds. A row GA returns
  without a usable hour bucket cannot be placed on a time-ordered feed, so it leaves the page — but not the counts,
  which keep describing the whole set; correcting them instead made a badge change value when its own tab was
  selected. An `ISalesRepActivitySource` that leaves `EventCount` null is counted one event per row.
* **The merged feed is bounded.** See [Activity feed](#activity-feed) for the paging window and what it costs.

Caveats inherent to the source, by design:

* **Latency** — GA4 processes events in up to 24–48 hours; these metrics never reflect same-day activity.
* **Hour precision** — GA reports are aggregates; all `last*Date` values are UTC hour-bucket starts, not event timestamps. The storefront renders them as approximate.
* **Sample, not record** — ad blockers, consent and untracked channels mean GA sees a subset of real activity; the UI carries a "based on tracked activity" caveat.
* **Caching** — the analytics module caches its responses per store and criteria, and briefly caches failures, so a repeated read costs no Google quota and a misconfigured property cannot burn it on a hot page. A first page of the feed reads at least a default page (20 rows) per category, so over the same scope and period the badges (`take: 0`), a shorter dashboard list and the first page are one cached read, not three. The TTLs and the setting that controls them belong to that module — see its README rather than trusting numbers restated here.
* **When reporting is unavailable** — a failed read **throws** in the analytics module (unconfigured store, refused credential, Google outage alike) rather than answering with an empty list, so this module can tell "reporting is broken" from "this customer did nothing". The activity feed asks first whether the store is configured — an unconfigured store is a state, not a failure to log — and catches a failed read per category and logs it: the analytics tabs come back empty while orders and customers keep working, because one outage must not empty a rep's whole feed.

## Tracked metrics from the platform's own analytics store

A store can read the same metrics from the platform's own analytics event store instead of Google Analytics: the optional **`VirtoCommerce.Analytics`** module, which the storefront writes to directly. The store setting **`SalesRep.TrackedActivity.Source`** chooses the source: `GoogleAnalytics` (the default) or `Platform`. `Platform` is honoured only while the Analytics module is installed, its storage is available and `Analytics.Enabled` is on for the store; otherwise the reads fall back to Google Analytics, and `isAnalyticsAvailable` says whether either source answered. The store's storefront must carry the tracker that writes to that store (the `analytics` module of vc-frontend): without it the source is available and empty. The GraphQL fields are the same for both sources; the dates differ, as described below.

| Metric (GraphQL field) | Event in the store | Notes |
|---|---|---|
| `salesRepActivities` → `searches`, `salesRepCustomerInsights.searchTerms`, `lastSearchTerm` | `search` | the term is lower-cased; one row per search |
| `salesRepActivities` → `productViews`, `salesRepCustomerInsights.browsedProducts`, `lastViewedProduct` | `view_item` | the subject is the product **code**, resolved against the catalog as before |
| `salesRepActivities` → `logins`, `visitsCount`, `lastWebLogin` | `session_start` | a visit, not a sign-in: a storefront session of a signed-in customer in one browser tab, counted again when they switch organization. A customer who opens products in new tabs makes several. A sign-in itself is stored without an organization, so it cannot be attributed to a customer here |

What changes for a reader:

- **Exact times.** Feed rows carry `precision: exact` and a `count` of 1, where Google Analytics gives an hour bucket. The insights lists carry their last date under `sort: "count"` too, where Google Analytics returns null.
- **No processing lag.** An event is readable seconds after it happened, so the storefront hub drops its "can take up to 48 hours" mark.
- **The same audience, with one difference.** Only customers' own sessions (`SessionKind = self`) of the organizations the rep serves; the storefront activity of the reps who serve those organizations is left out by user id. Those are the reps of today: the store does not mark who was a rep when an event happened, as the `is_sales_rep` dimension does for Google Analytics, so the own sessions of a rep who has since been unassigned read as the customer's.
- **History starts when the store starts collecting and ends at its retention.** Nothing is imported from Google Analytics, and events older than `Analytics.RetentionDays` are deleted, so an "all time" total covers that window.
- **A failing store is "unavailable", not an error.** As with Google Analytics, a read that fails leaves the orders and customers of the feed and the database fields of the summary in place and turns `isAnalyticsAvailable` off.
- **`ISalesRepAnalyticsScope` does not apply.** That scope builds Google Analytics filters; the platform reads are scoped by `ISalesRepPlatformAnalytics`.

The module's `.Core` assembly ships in this module's package (`module.keep`), so a platform without the Analytics module still starts this one. The diagnostics endpoint describes Google Analytics only.

## Sales Rep Hub assistant

The assistant reads the figures a rep may already see, sends a compact snapshot of them to a language model, and returns an analysis of the situation plus at most three next steps, each with the figures behind it. The rep picks one of four goals: `repeat-orders` (customers due against their own order rhythm), `average-order-value`, `win-back` (customers who stopped ordering through the rep) and `search-gaps` (what customers search for and do not find). The query is `salesRepAssistantAdvice(storeId, goal, organizationId, cultureName, currencyCode, refresh)` on the `sales-rep` schema; without `organizationId` it covers the rep's whole book.

**What leaves the platform.** One request per answer to the configured provider (Anthropic's Messages API by default), holding a fixed instruction text and a JSON snapshot:

* no names, emails or phone numbers of people or organizations: customers appear as opaque refs (`C1`, `C2`, ...) that only the server maps back to organization ids;
* order figures in the snapshot currency, as days-ago integers instead of dates: counts, totals, averages, the order rhythm (gaps between order days over 24 months), the largest order, 13 months of monthly totals, open cart units and the rep's overdue task count;
* for a store whose `SalesRep.TrackedActivity.Source` is `Platform` and whose analytics store is available: visits, searches and product views per customer, the products viewed (code and catalogue name: product names are catalogue data, resolved in one batched lookup in the store's catalogue), and **search terms, which are text customers typed**. They are capped (5 per customer, 10 for one customer or the book), cut to 64 characters, stripped of control and format characters, and only ever sent as JSON string values. A term containing an email address, or one that is a phone number in international form (`+` and seven or more digits), is dropped; other digit-heavy terms stay, because part numbers look the same and are what `search-gaps` is about. A name a customer typed into the search box cannot be told apart from a product name and is sent as typed: this is why the feature is off by default, and an operator turning it on accepts it. Google Analytics is never read for the assistant.

The same figures obey the module's data-isolation rule: only the organizations the rep serves, and orders and carts the rep created. In book scope the 20 most relevant customers for the goal are sent, and the first 10 of them with tracked activity and open carts.

**Answers.** `status` is `ok`, `pending` (still being produced: ask again), `no_data` (nothing to analyse, and for `search-gaps` no search term at all; no call is made), `limit_reached` or `unavailable`. `unavailable` covers everything a rep can do nothing about (the store setting off, no provider or key, a provider error, a refusal, a cut-off or invalid answer), as `isAnalyticsAvailable: false` does for tracked figures: never a GraphQL error, with the cause in the server log under a reason code. The answer is validated before it is returned: at most three steps, only known figure ids, and refs the snapshot does not hold are dropped. A caller who serves no organization in scope, or names a store they may not, gets `null`.

**Waiting.** The query waits for the answer at most `SalesRep.Assistant.RequestTimeoutSeconds`, then answers `pending`; the call is not cancelled, finishes in the background and fills the cache. Asking again with the same arguments joins the call in flight or reads the cache, never starts a second one, and is not counted again. After `pending`, poll without `refresh`: a poll joins the call in flight before it looks at the cache, so it never returns the answer a refresh is replacing. A `refresh` of an answer younger than 60 seconds returns that answer (a double click, or a client polling with `refresh`). A failed call is remembered under its own key: for a minute a refresh answers `unavailable` without a new call, while an ordinary ask still gets the last good answer. A failed call answers `unavailable` for one minute without a new call. The in-flight registry, the answer cache and the daily counters live in each platform instance's memory: with several instances, each keeps its own, so a rep's limit is per instance and a restart clears them.

**Enabling it.**

1. Put the provider's API key in the platform configuration, never in a setting (the settings API and the admin UI can read settings):

   ```json
   "SalesRep": {
     "Assistant": {
       "ApiKey": "sk-ant-...",
       "ProviderTimeoutSeconds": 120,
       "UseFallbackModel": true
     }
   }
   ```

   or the environment variable `SalesRep__Assistant__ApiKey`. Without a key the assistant answers `unavailable` and never calls out.
2. Turn on `SalesRep.Assistant.Enabled` for the store.
3. Grant `sales-rep:assistant` (see [Permissions](#permissions)). The permission is checked for the caller, as `sales-rep-documents:read` is; once granted, the book covers every organization the rep serves.

**What a snapshot costs.** A snapshot is built at most once per 15 minutes per rep, store, goal, scope and currency, next to a model call that takes seconds. Measured in the component harness for a book of two customers on cold caches: 35 database reads (orders 9, carts 3, tasks 1, memberships 1, currencies 1; the rest are the sign-in and store checks and settings reads, which are cached once warm). A full book (20 customers, 10 read in detail) adds one cart read per detailed customer, about 43 database reads, plus the analytics store when the source is `Platform`: one lookup of the reps to leave out, one grouped read of the book's search terms, and four reads per detailed customer (five for a customer without a visit in 60 days), and one batched catalogue lookup for the viewed products' names. In all about 85 to 95 reads on cold caches. One customer costs about 12 reads once caches are warm.

**Refusals and the fallback model.** The model can decline a request for policy reasons. With `UseFallbackModel` on (the default) the default provider asks Anthropic to retry a declined request server-side on the model it recommends for that kind of refusal, inside the same call, so the rep usually still gets an answer; that answer then comes from another model than `SalesRep.Assistant.Model`. With it off, the request is processed on the configured model only, and a refusal answers `unavailable` (reason `refused` in the log).

**Cost guard.** A model call is made only when the store setting is on, a key is configured and the snapshot holds something to analyse. Answers are kept for `SalesRep.Assistant.CacheExpirationMinutes` per rep, store, goal, scope, language and currency; a kept answer is free. Each rep may cause at most `SalesRep.Assistant.DailyRequestLimit` calls per UTC day, `refresh` included; the counters are kept by the assistant itself, so cache settings (or caching turned off) cannot lift the limit, and the limit is checked before a snapshot is built. The fixed instruction text is sent as a cached prompt block.

**Another provider.** The model sits behind `ISalesRepAdviceProvider`; register another implementation after the module's to replace Claude. It runs past the request that started it, so it must not depend on request-scoped services.

## How it works

A sales rep is not a new entity — the module composes three pieces of existing platform data, so it owns **no database tables** and adds **no EF migrations**:

* a **Contact** (`Member`, from the Customer module) — the rep's profile; its id is the canonical id of a sales rep;
* an **ApplicationUser** (platform security) — the login account;
* a **role granting `sales-rep:access`** — assigned per organization via `OrganizationMembership` (the rep serves those specific customers) and/or globally (the user *is* a sales rep, but a global role on its own serves **no** organization — it never means "serves everyone").

A user *is* a sales rep whenever they hold the `sales-rep:access` permission — never by matching a role id or name. Searching for reps returns the union of users holding the global role and users holding the role through a per-organization membership.

```mermaid
graph LR
    C["Contact / Member<br/>(profile)"]
    U["ApplicationUser<br/>(login account)"]
    R["Role → sales-rep:access"]
    O1["Organization A"]
    O2["Organization B"]

    C -- MemberId --- U
    U -- global role --> R
    U -- OrganizationMembership --> O1
    U -- OrganizationMembership --> O2
    O1 -. per-org role .-> R
    O2 -. per-org role .-> R
```

### Statistics, filter rules and sort rules

The dashboard numbers are **aggregated in the database**: the module reads the Orders and Cart stores directly (grouped `SUM` / `COUNT` / `MAX`) instead of loading rows into memory, then converts every order/cart currency to the requested one at current rates. The requested currency is resolved once per query by a shared policy (`ISalesRepCurrencyResolver`, used by every money-bearing query): an explicit `currencyCode` argument if given, else the store's default currency, else the platform primary. Every statistics query is scoped two ways — to the organizations the rep serves (membership) **and** to the data the rep *created* (their own orders/carts) — the same data-isolation rule the rest of the module follows.

**Filter rules** are the single, server-owned vocabulary for "which records count". A rule has a stable `name` and resolves to the underlying filter — order statuses, a cart type/status set, or a customer segment — as an overridable mapping (`IFilterRuleResolver`), applied as one optional `filter` argument (omit → the baseline set; unknown name → fail closed). The two data-derived rule sets only offer rules with data behind them, read **in the caller's scope** — served organizations, own created orders, plus the `organizationId` and `period` the storefront's list is using: order statuses come from a `DISTINCT` over those orders (`ISalesRepOrderStatusService`, cached), so an ERP-introduced status shows up and an unused one doesn't; the top-seller badges are the categories that scope's sales actually fall into. Resolvers get the scope as a `SalesRepFilterRuleContext` (built from the query on the discovery path and from the reader's criteria on the apply path), so discovery and resolution always agree and a selectable rule never yields an empty list. Within a domain the **same resolver drives every reader** — the orders list and the order statistics; the customers list and the "my customers" counts — so a filtered list and its matching statistic always reconcile (a component test asserts `salesRepOrders.totalCount == statistics.count` for a given rule). Extensibility:

* **Add/recompose rules** — register a replacement resolver (`ISalesRepOrderFilterRuleResolver` / `ISalesRepCartFilterRuleResolver` / `ISalesRepCustomerFilterRuleResolver` / `ISalesRepTopSellerFilterRuleResolver`); the last registration wins. Customer segments ship with a single **All** baseline (passthrough); the seam is there for projects to add real segments.
* **A rule the standard criteria can't express** (e.g. *"stale, or item-less"* orders, or an *"active"* customer segment) — the resolver applies onto the reader's criteria, and each reader exposes a seam to add the predicate: a `BuildQuery` override on the statistics/counts services, or narrowing the members search (`ObjectIds`) for the customers list. Wire it for every reader in the domain so they stay consistent.

**Sort rules** are the parallel axis for *ordering* (`ISortRuleResolver` — `ISalesRepOrderSortRuleResolver` maps a rule to the order search's sort expression, e.g. *recent* / *total*; `ISalesRepCustomerSortRuleResolver` maps it to a spec; `ISalesRepTopSellerSortRuleResolver` maps it to the Top Sellers ranking metric). The rule `name` carries an optional X-Order-style `:asc`/`:desc` **direction suffix**, parsed once in `SortRuleResolverBase`: each rule declares its `DefaultDirection` and whether it `SupportsDirection`, so the base applies the default when no (or a garbage) suffix is given, applies a supported suffix, and **throws** on a valid-but-unsupported direction on a recognized rule (e.g. `recent:asc`) — while an unknown *rule name* still falls back to the default. Kept a *separate* input from filter rules, so a domain's *N* filters and its handful of orderings never multiply into one combinatorial list. A sort only reorders, so an unknown/empty selection resolves to the domain **default** — it never fails closed on the name. The customers list's order-derived orderings (*my last orders*, *ytd purchases*) can't be a member column, so the handler ranks the served organizations by the rep's per-organization order aggregate — one grouped query (`GetStatisticsByOrganizationAsync`), the same aggregate that backs the inline per-row purchase columns.

**Top Sellers** is an *orders-only* ranking, **aggregated in the database** like the statistics above: it groups the rep's own order line items by product with `SUM` (units = Σ quantity, revenue = Σ price × quantity) straight from the Orders store — returning one row per product/currency instead of loading raw line items — then folds a currency mix to the requested currency in memory. A line item is a self-contained snapshot (name / sku / image / category are denormalized on it), so the ranking and the row display need no catalog read. Its only catalog touch is the category badges (`ISalesRepTopSellerFilterRuleResolver`): it lists the store catalog's top-level non-hidden categories (`ICategorySearchService`) the rep actually sold into — one cached `DISTINCT CategoryId` over the rep's line items, then those categories' outlines for the store catalog (`ICategoryService`) map each to its top-level ancestor — and a selected badge narrows the ranking to the sold categories under it (`CategoryIds` on the criteria — a plain database predicate). Keying on categories rather than products keeps the work proportional to the catalog structure however many products the rep has sold, and the data-isolation rule holds because every category comes from the rep's own line items.

### Customer wishlist sharing

A sales rep can **publish a shopping list to a customer organization**: the list becomes visible to that organization's members, read-only, so they can review it and add its items to their own cart. This adds a `Customer` sharing scope to the platform's existing wishlist sharing (the Cart Experience API) **without forking it** — the module extends the X-Cart sharing pipeline (`ICartSharingService`) rather than replacing it.

* **Any number of target organizations per list, one link.** Sharing goes through the standard X-Cart `createWishlist` / `changeWishlist` mutation with `scope: "Customer"` plus `addSharedWithIds` / `removeSharedWithIds` (customer organization ids — deltas, so adding a second customer never revokes the first) and an optional `message`, saved with the share and returned as `sharingSetting.message`. There is no separate "share" mutation, so saving a list and its sharing is one call. The `/shared-list/{sharingKey}` link is the platform's existing one and the key is stable across edits; `sharingSetting.targets` lists every organization with its resolved `name` / `subtitle` / `imageUrl`, whether or not the rep still serves it. The legacy single `sharedWithId` keeps its single-target meaning for the storefront that has only one picker: it replaces the organization the list is shared with, changes nothing when it already names it, and is refused when the list has several recipients - a client that cannot see the set is never allowed to silently revoke it.
* **Read access (data isolation).** The list's owner (the rep) always sees it; a customer member sees it only when their **active organization** is one of the targets, and never sees the other recipients (`sharingSetting.targets` / `sharedWithId` resolve for the owning rep only; the `message` is visible to recipients) — a member of any other organization, or an anonymous visitor, is denied. Customers get read-only access (add to cart, not edit); the rep keeps write.
* **Owner-only sharing.** Changing a list's scope or its recipients, and removing the list, are refused for anyone but the list's owner — the rep who created it. This is X-Cart's rule for every scope, not a Sales Rep one; a targeted customer holds read access and could never reach these paths anyway.
* **Write authorization.** Adding organizations to the `Customer` scope is gated server-side: the caller must be a **Sales Rep who actually serves every organization being added** — the same *serves-organization* check `sendCustomerCommunication` uses, so *"can share with an org" == "can message it"*. A non-rep, or a rep targeting an organization they don't serve, is rejected (`Access denied.`); this is not a frontend-only gate. Removing an organization needs no such check — the list owner can always revoke, even after being unassigned from that organization. A `Customer` list must keep at least one target; "stop sharing" is the `Private` scope.
* **Notification.** Telling the customer their list is ready reuses the `sendCustomerCommunication` mutation above (the rep's message plus the shared-list link) — no new notification surface.

Implementation-wise the module registers a `SalesRepCustomerCartSharingScopePolicy` (an `ICartSharingScopePolicy` in X-Cart's additive sharing-scope registry) that teaches the pipeline the `Customer` scope's visibility, write-authorization and target-resolution rules; the enum value appears on the core wishlist schema automatically. The serves-organization gate is a single shared service (`ISalesRepOrganizationAccessService`) used by both the sharing authorization and the query/communication handlers, so *"which organizations does this rep serve"* has one implementation.

### Documents library

A shared library of sales materials: a back-office manager uploads categorized files; storefront reps browse, search and download them. Files live in the **file-experience-api** `sales-rep-documents` scope; the module adds a metadata sidecar table (`SalesRepDocumentMetadata`, unique `FileId` — the module's first EF migration).

* **Two-step intake.** Step 1 uploads the bytes through the shared file-experience-api endpoint (`POST /api/files/sales-rep-documents`); step 2 registers (claims) the file in the library (`POST /api/sales-rep/documents`) — creates the metadata row and stamps the file's owner. A file is a **library document only once claimed**: an uploaded-but-unregistered blob is readable by no one, and the generic `deleteFile` mutation may remove only such unclaimed leftovers — claimed documents are managed exclusively through the module's endpoints. Downloads go through the authorized `GET /api/files/{id}` (the module plugs its rules into file-experience-api's `IFileAuthorizationRequirementFactory`); raw blob URLs are never exposed.
* **Display name is the search surface.** The keyword filter and the name sort work on the display name; the raw file name is internal. The display name is always stored — it falls back to the file name at registration.
* **Case-insensitive matching by DB collation, not code.** On PostgreSQL the migration creates the platform's `case_insensitive` ICU collation and applies it to the metadata `Name` and `Category` columns (the VCST-4523 platform approach). On SqlServer and MySql the behavior follows the **server/database default collation** — case-insensitive in their standard configurations, but a database created with a case-sensitive or binary collation makes category filtering and keyword search case-sensitive there; only PostgreSQL is pinned by the module itself. Category values are **not normalized** — each document keeps the casing it was saved with; values differing only by case count as one category for filtering and counting, and the category listing shows one representative casing of the group (typically the first created). ⚠️ **PostgreSQL 18+ is required** for the documents keyword search — older versions reject `LIKE` on nondeterministic collations. This is not a floor this module introduces: the platform pins the same `case_insensitive` collation on user, role and dynamic-property columns it filters with `Contains`, so the stack-wide floor is already 18.
* **Delete behavior.** A document spans three layers — the physical blob, the file record (`AssetEntry`), and the metadata row. Only the module endpoint manages all three; the generic admin tools each operate on one layer, and the residual orphan cases are deliberate (no self-healing reads, no cleanup jobs):

  | Removal surface | Blob | File record | Metadata |
  |---|---|---|---|
  | `DELETE /api/sales-rep/documents?ids=` | deleted | deleted | deleted (converging cleanup: file-store failures are logged and never abort it — the metadata sweep always completes, and the file-experience-api record-delete cascade usually empties it first; see the residuals note below the table) |
  | GraphQL `deleteFile` | deleted | deleted | deleted (event cascade) — denied for claimed documents |
  | `DELETE /api/assetentries` | survives (orphan blob) | deleted | deleted (event cascade) |
  | Assets workspace / manual blob deletion | deleted | survives | survives — the document still lists, its download fails |

  The module delete's converging cleanup has two residual cases, both tolerated debris (as everywhere in the platform):
  - **Leaked blob** — the file record was deleted but the blob removal failed. Invisible to the application (nothing references it); removable with the asset admin tools.
  - **Still-claimed file** — the file-record delete itself failed, and the metadata sweep removed the document anyway. The file keeps its owner stamp, so it stays downloadable through `GET /api/files/{id}` by any `sales-rep-documents:read` holder while appearing in no listing; the module delete can no longer reach it (no metadata row) and the generic `deleteFile` refuses it (still claimed). Recourse: delete its `AssetEntry` via the assets admin tools (`DELETE /api/assetentries`) — that removes the record, and any blob it leaves behind is the first case.

  A document delete is always **permanent**: the `softDelete` flag on the published `ISalesRepDocumentService.DeleteAsync` contract is not supported and throws `NotSupportedException` (the platform's own default for an unimplemented soft delete is to delete *nothing*, so silently hard-deleting would invert that contract).

* **Deployment — required.** The `sales-rep-documents` upload scope is **not** self-registered by the module; it must be declared in the platform's `FileUpload` configuration (`appsettings.json` / deploy config), exactly as every file-experience-api scope is (the Quote module's `quote-attachments` works the same way — file-experience-api binds the whole scope list from `FileUpload` config, and no module contributes scopes in code). Until the entry is present, step-1 upload fails with `INVALID_SCOPE` — returned as **HTTP 200 with `succeeded: false` in the body, not an HTTP error status** — so nothing can be registered and the library stays silently empty on that environment. `MaxFileSize` must exceed the largest document you expect to host. Example:

  ```json
  "FileUpload": {
    "Scopes": [
      {
        "Scope": "sales-rep-documents",
        "MaxFileSize": 52428800,
        "AllowedExtensions": [ ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".csv", ".zip", ".png", ".jpg", ".jpeg", ".gif", ".webp" ],
        "AllowAnonymousUpload": false
      }
    ]
  }
  ```

## Administration

The module ships an embedded VC-Shell application (menu title **Sales Reps**) with a Sales Reps list plus supporting views (**Blocked**, **Not assigned**, **Organizations**, **Not assigned organizations**) and a details blade covering the whole aggregate: **Account** (login email, password, store, role), **Profile** (name — **first and last name are required** — salutation, birth date, time zone, language, currency, about), **Contact methods** (emails, phones, addresses), and **Served organizations** (multi-select), with **Block / Unblock** actions.

It is backed by a REST API under `/api/sales-rep`. Managing a rep is a customer-management action, so endpoints reuse existing permissions — the Customer module's member permissions for the profile and platform security permissions for the account (exactly as the customer member-detail *Accounts* widget does):

| Method & route | Purpose | Permissions |
|----------------|---------|-------------|
| `POST /api/sales-rep/search` | Search sales reps (global ∪ per-org). | `customer:read` |
| `GET /api/sales-rep/roles` | Roles granting `sales-rep:access`. Read-only — the default role is seeded at module startup, never by this call. | `customer:read` |
| `GET /api/sales-rep/{id}` | Get a rep aggregate by contact id. | `customer:read` |
| `POST /api/sales-rep` | Create a rep (contact + account + memberships). Refused saves return **400** (see Profile validation). | `customer:create` + `platform:security:create` |
| `PUT /api/sales-rep` | Update a rep (profile + account + inline password). Refused saves return **400** (see Profile validation). | `customer:update` + `platform:security:update` |
| `DELETE /api/sales-rep?ids=` | Delete reps; cascades to the account. | `customer:delete` + `platform:security:delete` |
| `POST /api/sales-rep/{id}/block` | Lock the rep's account. | `platform:security:update` |
| `POST /api/sales-rep/{id}/unblock` | Unlock the rep's account. | `platform:security:update` |
| `POST /api/sales-rep/{id}/password` | Set a new account password. | `platform:security:update` |

### Profile validation

`POST` / `PUT /api/sales-rep` validate the submitted aggregate before anything is persisted, and refuse it with **400** and the failing rule's message (a rejected save writes nothing — no half-built contact, no account):

| Rule | Applies to |
|------|------------|
| First name and last name are **required**, max 128 characters each | always |
| Middle name max 128 characters, salutation max 256 | always |
| A login email (or user name) is **required** | create only — on edit the account already has one |
| Every supplied address needs country, city, address line 1 and postal code | always |

Free-text fields are trimmed before validation, so a whitespace-only value is rejected rather than stored, and a padded login email cannot become the account's user name.

**Why first and last name are required.** The storefront X-API publishes `contact.firstName`, `.lastName` and `.fullName` as **non-null** GraphQL fields. A contact with no name therefore fails to resolve in every query that reads the current user — including the sign-in page context — which locks that user out of the storefront entirely (VCST-5759). `fullName` is derived from the name parts, so requiring them covers all three.

**Scope of the enforcement.** These rules are enforced on the Sales Rep aggregate save path — the one place where the contact, the login account, the role and the organization memberships are written together. A sales rep is an ordinary `Contact`, so the other contact writers in the platform (the Contacts blade, `POST /api/members`, customer import, and the storefront's own `updatePersonalData` mutation) can still clear a name; the underlying non-null-over-nullable mismatch lives in the Experience API schema and is deliberately **not** addressed here.

The app also carries a **Documents library** section (list, upload, edit, pin, delete), backed by `/api/sales-rep/documents` with one permission per endpoint (read means read, write means write — see Permissions):

| Method & route | Purpose | Permission |
|----------------|---------|------------|
| `POST /api/files/sales-rep-documents` | Step 1: upload the bytes (shared file-experience-api endpoint); returns the file id. | authenticated |
| `POST /api/sales-rep/documents` | Step 2: register (claim) the uploaded file (+ optional category / name / summary / page count / preview). | `sales-rep-documents:write` |
| `POST /api/sales-rep/documents/search` | Paged / filterable list. | `sales-rep-documents:read` |
| `GET /api/sales-rep/documents/categories` | Keyword-filtered category counts. | `sales-rep-documents:read` |
| `PUT /api/sales-rep/documents/{id}/metadata` | Full-replace metadata (never changes pin state or the file link). | `sales-rep-documents:write` |
| `POST /api/sales-rep/documents/{id}/pin`, `.../unpin` | Single-pin toggle (at most one pinned document). | `sales-rep-documents:write` |
| `DELETE /api/sales-rep/documents?ids=` | Remove documents (converging cleanup — see Delete behavior). | `sales-rep-documents:write` |

It also carries an **Analytics diagnostics** blade — pick a store, run the checklist, read one row per stage with an expandable detail:

| Method & route | Purpose | Permission |
|----------------|---------|------------|
| `POST /api/sales-rep/analytics-diagnostics?storeId={id}&includeLiveData=true` | Runs the analytics module's seven connection stages with this module's expectations, then appends a `featureQuery` stage that executes the real insight queries through the production path and reports row counts. | `sales-rep:diagnostics` |

Each row is `{ stage, status, message, detail }` with `status` one of `Passed | Warning | Failed | Skipped`. Empty results are a `Warning`, not a failure — "no data yet" is the expected state until GA has processed traffic (24-48 h). `includeLiveData=false` skips the data stages to save Data API quota. Without the analytics module installed the response is a single `configuration` / `Failed` row saying so.

Full REST documentation is browsable through Swagger on any running platform instance at `https://{platform-host}/docs/index.html?urls.primaryName=VirtoCommerce.SalesRep`.

## Permissions

| Permission | Meaning |
|------------|---------|
| `sales-rep:access` | **Defines** a sales rep. Held by the rep via a role — globally and/or per organization. It is *not* an admin permission and does not gate the management API. |
| `sales-rep:diagnostics` | Run the analytics diagnostics endpoint and open its back-office blade. Back-office only; it gates no storefront data. |
| `sales-rep-documents:read` | Browse, search and download documents library files (storefront queries + admin read endpoints). |
| `sales-rep-documents:write` | Manage the documents library (upload/register, edit metadata, pin, delete). |
| `sales-rep:assistant` | Ask the Sales Rep Hub assistant (`salesRepAssistantAdvice`). Checked as a permission claim, as `sales-rep-documents:read` is; the organizations it covers are still the ones the rep serves. |

Permissions are granular and composed by **roles** — neither documents permission implies the other (a write-only holder cannot list or download; grant both to managers). Administrators pass every permission check.

The first time a rep is saved and no role yet grants `sales-rep:access`, the module seeds a default role named **"Sales Representative"**. On startup the module also seeds two more roles. **Advanced Sales Representative** (`sales-rep:access` + `sales-rep-documents:read` + `sales-rep:assistant`) is a *membership* role, assigned on an `OrganizationMembership` like **Sales Representative**. **Sales Rep Documents Manager** (`sales-rep-documents:read` + `sales-rep-documents:write` + `sales-rep:diagnostics`) is the single *back-office* role for whoever administers the feature: it deliberately does **not** carry `sales-rep:access`, because that permission is what turns a membership into a rep. Managing rep accounts themselves is not part of it — `SalesRepController` requires the Customer module's member permissions and the platform's security permissions, which are far broader than this feature and are not seeded here. Seeding never edits existing roles: it is suppressed when some role already carries the full permission set *or* a role with the seeded name exists, whatever its permissions — seeded roles belong to the administrator, who may edit or delete them, and may rename them as long as the permission list stays the same (reps are identified by the permission, never by a role's id). When a release **adds** a permission to a seeded role, a role renamed under an earlier release matches neither rule and a fresh role is seeded beside it; this release adds `sales-rep:diagnostics` to **Sales Rep Documents Manager**. The assistant release adds `sales-rep:assistant` to **Advanced Sales Representative**, for fresh installs only: on an install that already has that role, grant `sales-rep:assistant` to it (or to whichever role should ask the assistant) by hand.

A permission carried by a *membership* role reaches the rep's sign-in token only for the organization the token is issued for (the platform adds the permissions of the membership roles of the current organization when it issues a token). A rep whose role with `sales-rep:assistant` sits on another organization's membership is refused until they switch to an organization where their membership role carries it, or the permission is granted on a platform role.

## Settings

| Setting | Scope | Type | Default | Purpose |
|---------|-------|------|---------|---------|
| `SalesRep.Enabled` | Per store (public) | Boolean | `true` | Toggles visibility of the Sales Rep UI on a store's storefront. |
| `SalesRep.TrackedActivity.Source` | Per store (public) | Short text | `GoogleAnalytics` | Where searches, product views and visits are read from: `GoogleAnalytics` or `Platform` (the platform's own analytics store). See [Tracked metrics from the platform's own analytics store](#tracked-metrics-from-the-platforms-own-analytics-store). |
| `SalesRep.Assistant.Enabled` | Per store (public) | Boolean | `false` | Turns the Sales Rep Hub assistant on for the store; the storefront shows or hides the widget by it. See [Sales Rep Hub assistant](#sales-rep-hub-assistant). |
| `SalesRep.Assistant.Model` | Module | Short text | `claude-opus-5-5` | The model the default provider asks. |
| `SalesRep.Assistant.CacheExpirationMinutes` | Module | Integer | `1440` | How long an answer is kept per rep, store, goal, scope, language and currency. |
| `SalesRep.Assistant.DailyRequestLimit` | Module | Integer | `20` | Model calls per rep per UTC day; kept answers are free. |
| `SalesRep.Assistant.RequestTimeoutSeconds` | Module | Integer | `45` | How long the query waits before answering `pending` (cloud proxies cut requests at about 60 seconds). |
| `SalesRep.Statistics.CartCacheExpirationMinutes` | Module | Integer | `5` | Lifetime of the cached cart aggregates. `0` stops the family caching anything new. |
| `SalesRep.Statistics.OrderCacheExpirationMinutes` | Module | Integer | `5` | Same, for the order figures and the used-status vocabulary. |
| `SalesRep.Statistics.CustomerCountsCacheExpirationMinutes` | Module | Integer | `5` | Same, for the customer counts. |
| `SalesRep.Statistics.TopSellerCacheExpirationMinutes` | Module | Integer | `5` | Same, for the top-seller ranking and the sold-category vocabulary. |
| `SalesRep.Statistics.CartInvalidateOnChange` | Module | Boolean | `true` | Whether a cart change evicts that organization's cached cart aggregates. |
| `SalesRep.Statistics.OrderInvalidateOnChange` | Module | Boolean | `true` | Whether an order change evicts that organization's cached order figures and status vocabulary. |
| `SalesRep.Statistics.CustomerCountsInvalidateOnChange` | Module | Boolean | `true` | Whether an order change evicts that organization's cached customer counts. |
| `SalesRep.Statistics.TopSellerInvalidateOnChange` | Module | Boolean | `false` | Whether an order change evicts that organization's cached top-seller ranking. Off by default: the heaviest query, and nothing on the hub needs it fresh to the second. |

`SalesRep.Enabled` is a presentation switch only — it does *not* gate the backend X-API or the data it returns (those stay secured by rep-membership scoping). It is registered for the `Store` type and marked public, so the storefront reads it from `store.settings.modules`.

**Statistics cache behavior** is the product of the two axes above, per family, and both are read at runtime (no redeploy to change one). A flag governs entries created from then on: one cached while the flag was `false` carries no invalidation token, so it cannot be evicted until it expires.

| Expiration | `InvalidateOnChange` | Behavior |
|---|---|---|
| `0` | ignored | Nothing new is cached, so every read recomputes. An entry cached under a previous setting keeps serving until it expires — dropping the expiration to `0` does not flush what is already there. |
| `> 0` | `false` | Pure TTL cache: an entry can be up to its expiration old. |
| `> 0` | `true` | Cart/order changes evict the affected organization's entries; the expiration is only a ceiling. |

Invalidation is keyed by **(family, organization)**, so all of an organization's cached variants — periods, filters, currencies, reps — expire together. That is what makes the hub totals agree with the sum of their own customer cards, and what gives a rep their own edit back immediately: the domain events are published after the commit and the in-process bus awaits its handlers, so the entries are already gone before the mutation answers.

Two limits are worth knowing. A write that runs inside an `EventSuppressor` scope — bulk imports and other batch jobs do this — publishes no domain event, so its changes surface only when the expiration elapses. And these entries deliberately carry **no sliding window**: the expiration above is the whole lifetime, where every other platform cache entry would also die after `Caching:CacheSlidingExpiration` of inactivity.

> ⚠️ **Multi-instance deployments must configure `ConnectionStrings:RedisConnectionString`.** Cached values are never shared between instances; only *invalidations* are, over the platform's Redis backplane. Without it an eviction reaches only the instance that handled the mutation, and the others keep answering from their own entries until they expire — for every token-based platform cache, not just this one. Verify with `GET /health` (the "Redis health" check reports **Degraded** when unset) and the startup line `Successfully subscribed to Redis backplane channel VirtoCommerceChannel`.

## Dependencies

| Module | Why |
|--------|-----|
| `VirtoCommerce.Customer` | Contacts, organizations, `OrganizationMembership`, member permissions. |
| `VirtoCommerce.Orders` | Customer orders — search + hydration, and direct repository aggregation for order statistics and Top Sellers. |
| `VirtoCommerce.Cart` | Shopping carts / wishlists — direct repository aggregation for cart (project) statistics; persists the shared-list targets and message (`CartSharingSetting` + `CartSharingSettingTarget`). |
| `VirtoCommerce.XCart` | Wishlist-sharing pipeline (`ICartSharingService`) extended with the `Customer` scope for publishing a list to a customer organization. |
| `VirtoCommerce.Notifications` | Email delivery and templates for customer communications (`SalesRepMessageEmailNotification`). |
| `VirtoCommerce.PushMessages` | Storefront push notifications for customer communications. |
| `VirtoCommerce.Store` | Store scoping for accounts and X-API queries; per-store settings. |
| `VirtoCommerce.Catalog` | Top Sellers category badges — lists the store catalog's top-level categories (`ICategorySearchService`) and maps the categories the rep sold in to their top-level ancestor through the categories' outlines (`ICategoryService`, `WithOutlines`), which also covers a virtual store catalog. |
| `VirtoCommerce.Xapi` | GraphQL infrastructure for the scoped storefront schema. |
| `VirtoCommerce.FileExperienceApi` | Documents library file intake (`POST /api/files/{scope}`), storage facade (`IFileUploadService`), authorized download (`GET /api/files/{id}`), and the `IFileAuthorizationRequirementFactory` seam the module plugs its authorization into. |
| `VirtoCommerce.Assets` | `AssetEntryChangedEvent` subscription — cascades the documents metadata row when a file record is deleted. |
| `VirtoCommerce.Marketing` | **Optional.** Promotion coupons for `salesRepCoupons` (`IPromotionSearchService`, `ICouponSearchService`, `IPromotionUsageSearchService`, all in its `.Core`, shipped through `module.keep`). Consumed through `IOptionalDependency<T>`: absent or disabled, the query answers empty. |
| `VirtoCommerce.Analytics` | **Optional.** The platform's own analytics event store, read through `IAnalyticsEventSearchService` (in its `.Core`, shipped through `module.keep`) for a store whose `SalesRep.TrackedActivity.Source` is `Platform`. Consumed through `IOptionalDependency<T>`: absent, the reads fall back to Google Analytics. |
| `VirtoCommerce.TaskManagement` | **Optional.** Storage and CRUD for the rep's tasks (`IWorkTaskService`, `IWorkTaskSearchService`, both in its `.Core`). Consumed through `IOptionalDependency<T>`: absent or disabled, task reads answer empty and task writes error cleanly. The module is otherwise treated as a compiled library — this module adds no validation, migrations or model changes to it. |

## Tests

`tests/VirtoCommerce.SalesRep.Tests` holds three layers, selectable by the `Category` trait:

| Category | Where | What runs | Backend |
|----------|-------|-----------|---------|
| `Unit` | `UnitTests/` and the classes at the project root | Validators, mappers, resolvers, response groups and authorization handlers in isolation. | Mocks. |
| `Component` | `ComponentTests/` | The module's real services, repositories, GraphQL schema and REST controllers, called in-process. | The component harness (`SalesRepTestContext`): the module as the platform runs it (its own `Module.Initialize` and `PostInitialize`) among the real platform and the modules it runs with, each registered as its own `Module.cs` registers it (`Infrastructure/PlatformModules*.cs`); one in-memory SQLite database per module context, created with `EnsureCreated`; a RAM Lucene index. Three stand-ins only: the installed-module list, the sign-in token in the storefront tests, and Google's Analytics API, which answers from a seeded event pool when a test hosts the analytics module. |
| `StorefrontE2E`, `VCShellAppE2E` | `StorefrontE2E/`, `VCShellAppE2E/` | The real UIs, driven by Playwright. | The same harness, hosted on Kestrel inside the test process. |

`dotnet test` runs all three. The end-to-end tests also carry the `IntegrationTest` category, which `vc-build Test`, and so the module CI, leaves out by default (see below).

### End-to-end tests

The idea is to keep the component-test shape — seed through the harness, exercise the module, assert on the rows — and replace the direct GraphQL or REST call with browser actions on the real UI. Nothing external takes part: no running platform, no PostgreSQL, no Redis, no background jobs; the installed platform folder is not read. A test group is one xunit collection with `DisableParallelization = true` and one environment fixture: the backend on a loopback port, the group's seed, one browser. Tests inside a group share the environment and its data and each get their own signed-in browser context; groups run one after another.

| | `StorefrontE2E` | `VCShellAppE2E` |
|---|---|---|
| UI | The B2B storefront (`vc-theme-b2b-vue`): a vc-frontend clone on its Vite dev server, which the tests start once per run, or a build (the theme zip's `default` folder) that the test host serves. | The sales-rep VC-Shell app (`src/VirtoCommerce.SalesRep.Web/App`), served by the test host as static files under `/apps/vc-sales-rep/`. |
| Groups | `Customers/`: the rep's customers and a customer's page. `Calendar/` and `Tasks/`: the tasks page. `Calls/`: scheduled calls, from booking to the calendars. `WithoutTaskManagement/`: the hub without the task management module. `Dashboard/`: the hub dashboard's layout and widgets. `Tasks/` also holds the tasks page's layout group (`TasksLayout…`), which checks what fits at QA's audit widths rather than what works. The group README below says what each covers. | `SalesReps/`: an administrator creates a rep through the details blade and blocks one. |
| Backend surface | `/graphql` (one combined X-API schema) and `/connect/token`, plus the hub plugin's build on the platform's route for it, found through `store.plugins` as in production. | `/api/sales-rep/**` (the module's controllers, hosted as they are) plus replicas of the platform endpoints the VC-Shell framework and the blades call. |
| Sign-in | A JWT minted from the real claim producers, placed in `localStorage` before the first navigation. | The platform's Identity cookie, obtained from the host before the first navigation. |
| Needs on the machine | A storefront: `VC_STOREFRONT_BUILD` (a build) or `VC_STOREFRONT_DIR` (a clone), else a `vc-frontend` clone next to this repo, else a build two levels up; in a ticket folder that is `sources\vc-frontend`, then `front`. A clone needs `node_modules` and Node 22 on PATH. Plus the hub plugin built: `yarn build` in `StorefrontApp/`; a missing build, or one older than its sources, fails the groups with that command. | The built app: `yarn build:app` once in `App/` (output `App/dist`); `Content/vc-sales-rep` or `VC_VCSHELL_APP_DIR` also count. No node process at test time. |
| Without it | The groups fail with what is missing. | The group fails with the command that builds the app. |
| Run | `dotnet test --filter "Category=StorefrontE2E"`; the layout tests alone with `--filter "Kind=Layout"`, the rest with `--filter "Category=StorefrontE2E&Kind!=Layout"` | `dotnet test --filter "Category=VCShellAppE2E"` |
| Diagnostics | `bin/Debug/net10.0/StorefrontE2E-diagnostics/` | `bin/Debug/net10.0/VCShellAppE2E-diagnostics/` |
| Details | [StorefrontE2E/README.md](tests/VirtoCommerce.SalesRep.Tests/StorefrontE2E/README.md) | [VCShellAppE2E/README.md](tests/VirtoCommerce.SalesRep.Tests/VCShellAppE2E/README.md) |

Common prerequisites: the .NET 10 SDK and Playwright's Chromium for the referenced `Microsoft.Playwright` version (`pwsh bin/Debug/net10.0/playwright.ps1 install chromium`, once). `E2E_HEADED=1` shows the browser. A failing test reports the page URL and title, the start of the page text, the API or GraphQL errors, dialogs, failed requests and console errors it saw, plus a full-page screenshot in the diagnostics folder.

**On CI** the module workflow runs `vc-build Test`, whose default filter (`Category!=IntegrationTest`) leaves the end-to-end tests out. Its runner has none of what they need: the storefront is a separate repository, and the hub plugin and the VC-Shell app are built only by `vc-build Compress`, after the tests.

**In GitHub, on demand**, the `E2E tests` workflow (`.github/workflows/e2e-tests.yml`) runs both groups. Start it from Actions → E2E tests → Run workflow, or with `gh workflow run e2e-tests.yml --ref <module branch> -f frontend=<vc-frontend ref>`. "Use workflow from" is the module branch; the `frontend` input is the vc-frontend branch, tag or commit to test against, empty for its latest release:

- A sales-rep change: its branch, `frontend` empty.
- A change with a vc-frontend part: its branch, and its vc-frontend branch in `frontend`.
- A vc-frontend change alone, a UI kit change for example: `dev`, and that vc-frontend branch in `frontend`.

The run builds that storefront, the hub plugin and the VC-Shell app, serves the storefront build (`VC_STOREFRONT_BUILD`) and gives the contract test the same checkout (`VC_STOREFRONT_DIR`). Its summary names both commits; a failed run attaches the diagnostics folders as `e2e-diagnostics`. Only a person starts it and no branch rule requires it, so it never blocks a merge. GitHub shows the Run button once the workflow is on the default branch, and runs the copy on the branch picked.

**Writing a test.** Seed in the group's environment (`SeedAsync`, through the harness helpers: organizations, contacts, reps, accounts, orders, tasks), open a signed-in context with `OpenAsync`, act with Playwright, assert through the harness (`NewSalesRepDbContext()`, `GetRequiredService<IMemberService>()`, `UserManager`, `GetMembershipsAsync`, …). What the harness does differently from a platform:

* Databases are created with `EnsureCreated`, so nothing that only migrations create exists; every account, administrators included, comes from the seed (`ApplicationUser.IsAdministrator = true` makes one).
* Nothing indexes on its own (there are no background jobs): a read that goes through the index needs `IndexMembersAsync` / `IndexOrdersAsync` in the seed. Member searches with a type filter and keyword searches are such reads.
* Stores, settings, currencies and notifications are the platform's own. A test configures them as an administrator does: a store's sender address, trusted stores or settings through the store service (`SaveStoreAsync`, `SetStoreEmailAsync`), a module setting through the settings manager (`SetSettingAsync`), the Order.Status labels through the localizable settings (`TranslateOrderStatusesAsync`).
* The module's own startup runs: its roles and the Call task type exist before the test does anything (`beforeModuleStart` seeds what an earlier database held).
* The platform's audit trigger stamps every inserted row with the current time, whatever date it carries. A row from the past is saved and then backdated with a direct UPDATE (`SaveChangesKeepingDates`), as time passing would.
* Nothing is sent: an email is rendered from the module's template and saved as a message (`GetEmailMessagesAsync`), a push message is saved (`GetPushMessagesAsync`); there is no email gateway and no background job engine.
* Each host answers one request at a time. The page may still be fetching when a test reads, so tests reach the harness only through the environment's `RunExclusiveAsync`, which takes the same turn: a test reads after the page's requests, not between them. (The turn began when each in-memory SQLite database lived on one connection, which is not thread-safe; each DbContext now opens its own.)
* Nothing is cleaned up: the databases and the index live in memory and go with the group. In the storefront groups, a test that adds tasks or takes a customer away signs in as a rep of its own (`NewRepAsync`), so what it changes is nobody else's.
* With a clone, the run's first storefront page load takes about twenty seconds (Vite compiles on demand, then the storefront loads the hub plugin); every later one, in any group, takes about a second, as does a page from a build or the VC-Shell app.

**Combining the two surfaces** in one test — create a rep in the VC-Shell app, then sign in as that rep on the storefront — is possible on one host: register both surfaces on one container, select the authentication scheme per request the way the platform does (bearer header → JWT, otherwise the cookie), and give the environment an `Open…` method per UI. The two UIs live on different origins, so a test holds one browser context per UI; the data behind them is the same database. The storefront's own sign-in page can serve the second half, because the host's `/connect/token` implements the password grant. Not built yet.

## Documentation

* Epic: [VCST-5142 — Sales Rep Hub](https://virtocommerce.atlassian.net/browse/VCST-5142)
* Pull requests:
  * [#1 — VCST-5293: Sales rep VC-Shell administration UI](https://github.com/VirtoCommerce/vc-module-sales-rep/pull/1)
  * [#2 — VCST-4907 / VCST-5304 / VCST-5308: X-API endpoints for customers and sales reps](https://github.com/VirtoCommerce/vc-module-sales-rep/pull/2)
  * [VCST-5309: Sales rep dashboard statistics, sort rules & Top Sellers](https://virtocommerce.atlassian.net/browse/VCST-5309)
  * [VCST-5310 / VCST-5331: Push & email messaging to customer members](https://virtocommerce.atlassian.net/browse/VCST-5310)
  * [VCST-5332: Publish a shopping list to a customer organization](https://virtocommerce.atlassian.net/browse/VCST-5332)
  * [#12 — VCST-5730: Sales Rep documents library](https://github.com/VirtoCommerce/vc-module-sales-rep/pull/12)

> **Scope note.** The [Sales Rep Hub epic](https://virtocommerce.atlassian.net/browse/VCST-5142) describes the full storefront experience (KPI dashboards, customer tier badges, cross-customer order views, customer lists, etc.). This module delivers the backend foundation for it — the administration app, the REST API and the storefront X-API data surface, including the dashboard **statistics** data (order/cart/customer KPIs and filter rules). The complete storefront Sales Rep Hub UI (and features such as loyalty tiers and list management) is built on top of this module in the frontend and is not part of this repository.

## References

* [Virto Commerce Documentation](https://docs.virtocommerce.org)
* [Customer module](https://github.com/VirtoCommerce/vc-module-customer)
* [Experience API (X-API)](https://github.com/VirtoCommerce/vc-module-x-api)

## License

Copyright (c) Virto Solutions LTD. All rights reserved.

Licensed under the Virto Commerce Open Software License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at

<https://virtocommerce.com/open-source-license>

Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
