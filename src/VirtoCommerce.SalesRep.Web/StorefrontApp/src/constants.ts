import type { SalesRepPeriodType } from "./composables/useSalesRepPeriodFilter";
import type { WatchQueryFetchPolicy } from "@apollo/client/core";
import type { HostRouteNameType } from "@vc-frontend/core";

export const MODULE_ID = "VirtoCommerce.SalesRep";
// Boolean storefront setting shipped by the backend module (SalesRep.Enabled, default true).
export const ENABLED_KEY = "SalesRep.Enabled";
export const ROUTE_NAME = "SalesReps";
export const ROUTE_SEGMENT = "sales-reps";
export const NAV_LINK_ID = "sales-reps";
// Keeps the Sales reps link after Corporate items (mobile priority >30; desktop corporate items
// carry none, so an explicit value future-proofs ordering).
export const NAV_PRIORITY = 40;

export const MY_CUSTOMERS_ROUTE_NAME = "SalesRepMyCustomers";
export const MY_CUSTOMERS_ROUTE_SEGMENT = "my-customers";
export const MY_CUSTOMERS_NAV_LINK_ID = "sales-rep-my-customers";

// "Sales Rep Hub" left-rail widget section, registered via useNavigations for reps only.
export const HUB_SECTION_ID = "sales-rep-hub";
// Low priority so the hub leads the account rail, ahead of Purchasing (10).
export const HUB_NAV_PRIORITY = 5;
// Permission that defines a Sales Rep (backend module VirtoCommerce.SalesRep, granted via a role).
export const SALES_REP_ACCESS_PERMISSION = "sales-rep:access";

// Mirrors the backend's ModuleConstants.Sharing.CustomerScope. Core declares `sharedWithId` but not this value —
// only this module knows what a "Customer" target means.
export const CUSTOMER_SHARING_SCOPE = "Customer";

// Customer profile page: /company/my-customers/:organizationId, a sibling of the My customers list
// under "Company" (the "Sales Rep Hub" title comes from the left-rail section, not a URL segment).
export const CUSTOMER_PROFILE_ROUTE_NAME = "SalesRepCustomerProfile";
export const CUSTOMER_PROFILE_ROUTE_SEGMENT = `${MY_CUSTOMERS_ROUTE_SEGMENT}/:organizationId`;

export const CUSTOMER_ORDERS_ROUTE_NAME = "SalesRepCustomerOrders";
export const CUSTOMER_ORDERS_ROUTE_SEGMENT = `${CUSTOMER_PROFILE_ROUTE_SEGMENT}/orders`;
export const CUSTOMER_ORDER_ROUTE_NAME = "SalesRepCustomerOrder";
export const CUSTOMER_ORDER_ROUTE_SEGMENT = `${CUSTOMER_ORDERS_ROUTE_SEGMENT}/:orderId`;

// One customer's activity: the Activities page narrowed to them, under their profile like their orders.
export const CUSTOMER_ACTIVITIES_ROUTE_NAME = "SalesRepCustomerActivities";
export const CUSTOMER_ACTIVITIES_ROUTE_SEGMENT = `${CUSTOMER_PROFILE_ROUTE_SEGMENT}/activities`;

// All promotion coupons, under a customer's profile like their orders (VCST-6158). The list is store-wide, not
// per customer; the route keeps the rep in the customer's context.
export const CUSTOMER_COUPONS_ROUTE_NAME = "SalesRepCustomerCoupons";
export const CUSTOMER_COUPONS_ROUTE_SEGMENT = `${CUSTOMER_PROFILE_ROUTE_SEGMENT}/coupons`;

// The storefront's own order page: an order the rep placed opens there, where their buyer actions still
// work. The hub's page is read-only for everyone.
export const BUYER_ORDER_ROUTE_NAME = "OrderDetails" satisfies HostRouteNameType;

// A sibling of My customers rather than a child, since "my-customers/orders" would match the
// :organizationId segment.
export const ALL_CUSTOMER_ORDERS_ROUTE_NAME = "SalesRepAllCustomerOrders";
export const ALL_CUSTOMER_ORDERS_ROUTE_SEGMENT = "customer-orders";

// The organization an order belongs to — not core's CUSTOMER_NAME_FACET_NAME, which is the buyer who placed it.
export const ORDER_CUSTOMER_FACET = "organizationname";
export const CUSTOMER_ORDERS_SORT_FIELDS = { date: "createdDate", total: "total" } as const;
export const CUSTOMER_ORDERS_SORT_DIRECTION = "desc" as const;

// Default page size for the shared Orders widget; callers may override via the `limit` prop.
export const ORDERS_DEFAULT_LIMIT = 7;

// Sales Rep hub landing page; distinct route name from the account "Dashboard" (same label,
// different parents: /company vs /account).
export const DASHBOARD_ROUTE_NAME = "SalesRepDashboard";
export const DASHBOARD_ROUTE_SEGMENT = "dashboard";
export const DASHBOARD_NAV_LINK_ID = "sales-rep-dashboard";
// Header icon row link to the hub dashboard; first in the row, ahead of Bulk order (0).
export const HUB_HEADER_LINK_ID = "sales-rep-hub-header";
export const HUB_HEADER_LINK_PRIORITY = -10;

// Reporting: monthly revenue, orders and AOV across the rep's customers.
// Not "reporting": the host owns /company/reporting.
export const REPORTING_ROUTE_NAME = "SalesRepReporting";
export const REPORTING_ROUTE_SEGMENT = "customer-sales";
export const REPORTING_NAV_LINK_ID = "sales-rep-reporting";

// The rep's own activity page (VCST-5337); a sibling of the hub pages under "Company".
export const ACTIVITIES_ROUTE_NAME = "SalesRepActivities";
export const ACTIVITIES_ROUTE_SEGMENT = "activities";
export const ACTIVITIES_NAV_LINK_ID = "sales-rep-activities";
// Backend paging: take defaults to 20 and caps at 50; take 0 returns counts only (backs the tabs).
export const ACTIVITY_PAGE_SIZE = 20;
// The backend's paging cap (ModuleConstants.Activities.MaxSkip): past it the query returns NO rows while
// totalCount keeps describing the whole set, so the pager stops here.
export const ACTIVITY_MAX_SKIP = 500;
// Compact "My activity" dashboard widget shows the latest few events across all assigned accounts.
export const MY_ACTIVITY_TAKE = 5;
// The window the hub's activity surfaces show and the Activities page opens on: one window, so "View all" never
// shows less than a widget did, and the widget's analytics read is the page's first one. Labels say "this year".
export const HUB_ACTIVITY_PERIOD: SalesRepPeriodType = "year";
// Category vocabulary of salesRepActivities (the backend types it as free-form String).
export const ACTIVITY_CATEGORY = {
  orders: "orders",
  customers: "customers",
  searches: "searches",
  productViews: "productViews",
  logins: "logins",
} as const;
export type ActivityCategoryType = (typeof ACTIVITY_CATEGORY)[keyof typeof ACTIVITY_CATEGORY];
// Ordered — the page renders its tabs in this order, whatever order categoryCounts arrives in.
export const ACTIVITY_CATEGORIES: readonly ActivityCategoryType[] = [
  ACTIVITY_CATEGORY.orders,
  ACTIVITY_CATEGORY.customers,
  ACTIVITY_CATEGORY.searches,
  ACTIVITY_CATEGORY.productViews,
  ACTIVITY_CATEGORY.logins,
];
// Categories sourced from tracked analytics (hour-precision buckets), named by the caveat line. Membership
// sets, built once for the module; the array above carries the tab order.
export const TRACKED_ACTIVITY_CATEGORIES = new Set<string>([
  ACTIVITY_CATEGORY.searches,
  ACTIVITY_CATEGORY.productViews,
  ACTIVITY_CATEGORY.logins,
]);
// The categories salesRepCustomerInsights can rank by count — only their tabs offer Top | Recent.
export const RANKED_ACTIVITY_CATEGORIES = new Set<string>([ACTIVITY_CATEGORY.searches, ACTIVITY_CATEGORY.productViews]);

// Document library (VCST-5730). Read permission gates the widget, the page and the nav link;
// write implies read and administrators pass — both are resolved server-side, the client only
// checks for the read permission itself (an admin/writer also carries it through checkPermissions'
// isAdministrator shortcut or the role that grants access).
export const SALES_REP_DOCUMENTS_READ_PERMISSION = "sales-rep-documents:read";
// Layout block id — persisted as block.type in saved layouts, so it is load-bearing.
export const DOCUMENTS_BLOCK_ID = "documents";
export const DOCUMENTS_ROUTE_NAME = "SalesRepDocuments";
export const DOCUMENTS_ROUTE_SEGMENT = "documents";
export const DOCUMENTS_NAV_LINK_ID = "sales-rep-documents";
// Page size for the browse-all documents page (offset-as-cursor, like useSalesRepCustomers).
// 15 = three full rows of the grid's 5-card cap, so the pager appears only past three rows.
export const DOCUMENTS_PAGE_SIZE = 15;

// Tasks (VCST-5732). Backed by vc-module-task-management, an OPTIONAL backend dependency:
// the feature is gated on that module being installed, not on a setting of ours (see useSalesRepsConfig).
export const TASK_MANAGEMENT_MODULE_ID = "VirtoCommerce.TaskManagement";

// Tracked activity (VCST-5337). Read from Google Analytics by vc-module-google-ecommerce-analytics, an OPTIONAL
// backend dependency: the hub's GA-based parts show only while that module is installed and enabled.
export const GOOGLE_ANALYTICS_MODULE_ID = "VirtoCommerce.GoogleEcommerceAnalytics";

// The other source of tracked activity: the platform's own analytics store (vc-module-analytics), also an OPTIONAL
// backend dependency. A store reads it while this module's setting says so and that module collects for the store.
export const ANALYTICS_MODULE_ID = "VirtoCommerce.Analytics";
export const ANALYTICS_ENABLED_KEY = "Analytics.Enabled";
export const TRACKED_ACTIVITY_SOURCE_KEY = "SalesRep.TrackedActivity.Source";
export const TRACKED_ACTIVITY_SOURCE_PLATFORM = "Platform";
export const TASKS_ROUTE_NAME = "SalesRepTasks";
export const TASKS_ROUTE_SEGMENT = "tasks";
export const TASKS_NAV_LINK_ID = "sales-rep-tasks";
// Layout block id — persisted as block.type in saved layouts, so it is load-bearing.
export const TASKS_BLOCK_ID = "tasks";
// Page size for the Tasks page's task table (offset-as-cursor, like useSalesRepDocuments).
export const TASKS_PAGE_SIZE = 15;
// How long the Tasks page's list and dots wait for its filters to settle: a multi-select stays open for the next pick,
// so picks come in bursts, and each would otherwise refetch both.
export const TASKS_FILTERS_DEBOUNCE_MS = 300;
// Dashboard widget row cap — follows documents: default 5, max 10.
export const TASKS_DEFAULT_ROWS = 5;
export const TASKS_MAX_ROWS = 10;
// The one order every task surface asks for. A sort-rule name from salesRepTaskSortRules (an unrecognized name
// fails closed — keep it aligned with a real rule); no surface offers a sort control, so the rule list itself is
// not fetched.
export const TASKS_SORT_RULE = "due-date";
// The filter rule the dashboard's overdue notice links to and counts with (salesRepOverdueTaskCountQuery.graphql).
// A name the project does not offer falls back to every status, because the Tasks page drops a status no rule matches.
export const TASKS_OVERDUE_RULE = "overdue";
// Upper bound on the month query behind the calendar dots. A rep's month is tens of tasks; the cap only
// stops a pathological book of business from pulling an unbounded page for three dots a day.
export const TASKS_CALENDAR_MAX = 200;
// Calls (VCST-6314): a task of this type gets a time of day and a customer. The backend keeps the value in the
// TaskManagement.TaskTypes dictionary, so it reaches the type select through salesRepTaskTypes like any other.
export const CALL_TASK_TYPE = "Call";
// A new call starts at 9:00 on the rep's clock, picked in quarter hours.
export const CALL_DEFAULT_TIME = "09:00";
export const CALL_TIME_STEP_MINUTES = 15;
// The form picks a call's start only; a calendar event needs an end, so a call goes there as half an hour.
export const CALL_DURATION_MINUTES = 30;

// Coupons (VCST-6158). Backed by vc-module-marketing, an OPTIONAL backend dependency, gated like tasks.
export const MARKETING_MODULE_ID = "VirtoCommerce.Marketing";
// Layout block id — persisted as block.type in saved layouts, so it is load-bearing.
export const COUPONS_BLOCK_ID = "coupons";
export const COUPONS_DEFAULT_ROWS = 5;
export const COUPONS_MAX_ROWS = 20;
// Page size of the all-coupons page (offset-as-cursor, like the documents page).
export const COUPONS_PAGE_SIZE = 10;

// Backs the "New orders" card; order filter rules are raw order statuses, so this uses the "New"
// status (an unrecognized name fails closed — keep it aligned with a real status). The card's label
// quotes this status name in every locale, so changing it means retranslating those strings too.
export const NEW_ORDERS_FILTER = "New";
// Cart filter-rule name for the built-in "active carts" kind — backs the "Active carts" card.
export const ACTIVE_CARTS_FILTER = "active-carts";
// Default number of ranked products shown by the Top Sellers block (backend max is 10).
export const TOP_SELLERS_DEFAULT_TAKE = 5;

// Hub variables are day-stable by design (see buildStatisticsWindows), so the client's default
// cache-first serves what a card or list first saw until a page reload. Revalidating is cheap — the
// backend caches these criteria. The rule lists in useSalesRepRules stay cache-first: static data.
export const HUB_FETCH_POLICY: WatchQueryFetchPolicy = "cache-and-network";

export const DASHBOARD_LAYOUT_SCOPE = "salesRepDashboard";
export const CUSTOMER_PROFILE_LAYOUT_SCOPE = "salesRepCustomerProfile";

// Default row caps, per the design. Below the widgets' own page sizes, which stay the fallback for a
// widget rendered outside a layout.
export const ORDERS_DEFAULT_ROWS = 5;
export const ORDERS_MAX_ROWS = 20;
export const TOP_SELLERS_DEFAULT_ROWS = 5;
// The salesRepTopSellers API caps `take` at 10, so the input must not offer more.
export const TOP_SELLERS_MAX_ROWS = 10;
// Documents widget row cap (VCST-5730) — follows top-sellers: default 5, max 10.
export const DOCUMENTS_DEFAULT_ROWS = 5;
export const DOCUMENTS_MAX_ROWS = 10;
// salesRepCustomerInsights sort names: "count" ranks by occurrences (Top), "date" by the latest hour bucket (Recent).
export const INSIGHTS_DEFAULT_ROWS = 5;
export const INSIGHTS_MAX_ROWS = 20;
export const INSIGHTS_SORT_BY_COUNT = "count";
export const INSIGHTS_SORT_BY_DATE = "date";

// AI assistant (VCST-7003): the widget needs this public store setting on AND the rep's permission.
export const ASSISTANT_ENABLED_KEY = "SalesRep.Assistant.Enabled";
export const SALES_REP_ASSISTANT_PERMISSION = "sales-rep:assistant";
// Layout block id — persisted as block.type in saved layouts, so it is load-bearing.
export const ASSISTANT_BLOCK_ID = "assistant";
// A `pending` answer is still being generated on the server; asking again joins that generation and costs nothing.
export const ASSISTANT_POLL_INTERVAL_MS = 5000;
// The server keeps generating past the wait, so a rep who gives up here can ask again later and read the result.
export const ASSISTANT_MAX_WAIT_MS = 180_000;
