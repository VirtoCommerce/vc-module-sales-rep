import { isSalesRepAnalyticsEnabled, isTrackedActivityFromPlatform } from "./composables/useSalesRepsConfig";
import { COUPONS_BLOCK_ID, TASKS_BLOCK_ID } from "./constants";

export const METRIC_ENTRY_IDS = [
  "general",
  "new_orders",
  "orders_week",
  "orders_mtd",
  "orders_ytd",
  "purchased_mtd",
  "avg_order_value",
  "recent_orders",
  "active_carts",
  "my_customers",
  "top_sellers",
  "overdue_tasks",
  "customer_visits",
  "customer_searches",
  "customer_product_views",
  "activity_counts",
  "customers_ytd_purchases",
  "customers_last_year",
  "customers_last_order",
  "reporting_sales",
  "reporting_orders",
  "reporting_aov",
  "reporting_month_to_date",
  "reporting_vs_last_year",
  "coupon_uses",
] as const;

export type MetricEntryIdType = (typeof METRIC_ENTRY_IDS)[number];

/** The figures read from tracked customer activity (Google Analytics or the platform's own store). */
export const TRACKED_METRIC_ENTRIES: readonly MetricEntryIdType[] = [
  "customer_visits",
  "customer_searches",
  "customer_product_views",
];

export const METRIC_SECTION_FIELDS = ["what", "period", "freshness", "caveats", "reading", "actions"] as const;

export type MetricSectionFieldType = (typeof METRIC_SECTION_FIELDS)[number];

export type MetricSourceType = "ga" | "platform";

export type MetricSectionType = {
  field: MetricSectionFieldType;
  text: string;
};

export type MetricEntryType = {
  id: MetricEntryIdType;
  title: string;
  sections: MetricSectionType[];
};

export type MetricMessagesType = {
  te: (key: string) => boolean;
  t: (key: string) => string;
};

export type MetricPageType = "dashboard" | "customer_profile" | "reporting" | "activities" | "my_customers";

type MetricPageItemType = {
  entry: MetricEntryIdType;
  /** The layout block that shows the figure: hidden or unregistered there, the figure is not on the page. */
  block?: string;
  tracked?: boolean;
};

const ENTRIES_KEY = "sales_rep.metrics.entries";

export const METRIC_PAGES = {
  dashboard: [
    { entry: "general" },
    { entry: "new_orders", block: "new_orders" },
    { entry: "active_carts", block: "active_carts" },
    { entry: "orders_week", block: "orders_placed_week" },
    { entry: "orders_mtd", block: "orders_placed_mtd" },
    { entry: "orders_ytd", block: "orders_placed_ytd" },
    { entry: "my_customers", block: "my_customers" },
    { entry: "recent_orders", block: "orders" },
    { entry: "top_sellers", block: "top_sellers" },
    { entry: "overdue_tasks", block: TASKS_BLOCK_ID },
    { entry: "customer_searches", block: "my_activity", tracked: true },
    { entry: "customer_product_views", block: "my_activity", tracked: true },
    { entry: "customer_visits", block: "my_activity", tracked: true },
  ],
  customer_profile: [
    { entry: "general" },
    { entry: "new_orders", block: "new_orders" },
    { entry: "active_carts", block: "active_cart" },
    { entry: "purchased_mtd", block: "mtd" },
    { entry: "orders_ytd", block: "orders_ytd" },
    { entry: "avg_order_value", block: "aov" },
    { entry: "recent_orders", block: "orders" },
    { entry: "top_sellers", block: "top_sellers" },
    { entry: "coupon_uses", block: COUPONS_BLOCK_ID },
    { entry: "customer_visits", block: "customer_activity" },
    { entry: "customer_searches", block: "customer_activity" },
    { entry: "customer_product_views", block: "customer_activity" },
  ],
  reporting: [
    { entry: "general" },
    { entry: "reporting_sales" },
    { entry: "reporting_orders" },
    { entry: "reporting_aov" },
    { entry: "reporting_month_to_date" },
    { entry: "reporting_vs_last_year" },
  ],
  activities: [
    { entry: "general" },
    { entry: "activity_counts" },
    { entry: "customer_searches", tracked: true },
    { entry: "customer_product_views", tracked: true },
    { entry: "customer_visits", tracked: true },
  ],
  my_customers: [
    { entry: "general" },
    { entry: "customers_ytd_purchases" },
    { entry: "customers_last_year" },
    { entry: "customers_last_order" },
  ],
} as const satisfies Record<MetricPageType, readonly MetricPageItemType[]>;

export function metricSource(): MetricSourceType | undefined {
  if (!isSalesRepAnalyticsEnabled()) {
    return undefined;
  }

  return isTrackedActivityFromPlatform() ? "platform" : "ga";
}

function resolveField(
  id: MetricEntryIdType,
  field: MetricSectionFieldType | "title",
  source: MetricSourceType | undefined,
  messages: MetricMessagesType,
): string | undefined {
  const key = `${ENTRIES_KEY}.${id}.${field}`;
  const candidates = source ? [`${key}_${source}`, key] : [key];
  const found = candidates.find((candidate) => messages.te(candidate));

  return found ? messages.t(found) : undefined;
}

export function resolveMetricEntry(
  id: MetricEntryIdType,
  source: MetricSourceType | undefined,
  messages: MetricMessagesType,
): MetricEntryType | undefined {
  const title = resolveField(id, "title", source, messages);
  const sections = METRIC_SECTION_FIELDS.flatMap((field) => {
    const text = resolveField(id, field, source, messages);
    return text ? [{ field, text }] : [];
  });

  if (!title || !sections.some((section) => section.field === "what")) {
    return undefined;
  }

  return { id, title, sections };
}

export function pageMetricEntries(
  page: MetricPageType,
  options: { visibleBlocks?: ReadonlySet<string>; source?: MetricSourceType },
): MetricEntryIdType[] {
  const items: readonly MetricPageItemType[] = METRIC_PAGES[page];
  const { visibleBlocks, source } = options;

  return items
    .filter((item) => !item.block || !visibleBlocks || visibleBlocks.has(item.block))
    .filter((item) => !item.tracked || source !== undefined)
    .map((item) => item.entry);
}
