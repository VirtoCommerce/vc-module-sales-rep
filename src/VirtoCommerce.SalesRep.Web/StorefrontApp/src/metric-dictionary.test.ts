import { beforeEach, describe, expect, it, vi } from "vitest";
import { createI18n } from "vue-i18n";
import { customerProfileBlocks, dashboardBlocks } from "./layout/blocks";
import { couponsBlock } from "./layout/coupons-block";
import { customerActivityBlock } from "./layout/customer-activity-block";
import { documentsBlock } from "./layout/documents-block";
import { tasksBlock } from "./layout/tasks-block";
import {
  METRIC_ENTRY_IDS,
  METRIC_PAGES,
  metricSource,
  pageMetricEntries,
  resolveMetricEntry,
} from "./metric-dictionary";
import type { MetricPageType } from "./metric-dictionary";

const config = vi.hoisted(() => ({ analytics: true, platform: false }));
vi.mock("./composables/useSalesRepsConfig", () => ({
  isSalesRepAnalyticsEnabled: () => config.analytics,
  isTrackedActivityFromPlatform: () => config.platform,
}));

beforeEach(() => {
  config.analytics = true;
  config.platform = false;
});

// Fixture texts only: the real ones are merged in from the content work later.
function messagesOf(entries: Record<string, Record<string, string>>, locale = "en") {
  const i18n = createI18n({
    legacy: false,
    locale,
    fallbackLocale: "en",
    messages: { en: { sales_rep: { metrics: { entries } } } },
    missingWarn: false,
    fallbackWarn: false,
  });
  const { t, te } = i18n.global;
  return { t, te };
}

const FULL_ENTRY = {
  actions: "Actions text",
  caveats: "Caveats text",
  freshness: "Freshness text",
  period: "Period text",
  reading: "Reading text",
  title: "New orders",
  what: "What text",
};

describe("resolveMetricEntry", () => {
  it("returns the title and every section in display order, whatever the key order", () => {
    const entry = resolveMetricEntry("new_orders", "ga", messagesOf({ new_orders: FULL_ENTRY }));

    expect(entry).toEqual({
      id: "new_orders",
      title: "New orders",
      sections: [
        { field: "what", text: "What text" },
        { field: "period", text: "Period text" },
        { field: "freshness", text: "Freshness text" },
        { field: "caveats", text: "Caveats text" },
        { field: "reading", text: "Reading text" },
        { field: "actions", text: "Actions text" },
      ],
    });
  });

  it("skips the optional sections an entry does not have", () => {
    const entry = resolveMetricEntry(
      "top_sellers",
      "ga",
      messagesOf({ top_sellers: { title: "Top sellers", what: "What text", reading: "Reading text" } }),
    );

    expect(entry?.sections).toEqual([
      { field: "what", text: "What text" },
      { field: "reading", text: "Reading text" },
    ]);
  });

  it("prefers the variant for the store's source over the plain text", () => {
    const messages = messagesOf({
      customer_visits: {
        title: "Visits",
        what: "Plain what",
        what_ga: "GA what",
        what_platform: "Platform what",
        freshness_ga: "Up to 48 hours",
      },
    });

    expect(resolveMetricEntry("customer_visits", "ga", messages)?.sections).toEqual([
      { field: "what", text: "GA what" },
      { field: "freshness", text: "Up to 48 hours" },
    ]);
    expect(resolveMetricEntry("customer_visits", "platform", messages)?.sections).toEqual([
      { field: "what", text: "Platform what" },
    ]);
  });

  it("falls back to the plain text when the source has no variant", () => {
    const messages = messagesOf({ customer_visits: { title: "Visits", what: "Plain what", what_ga: "GA what" } });

    expect(resolveMetricEntry("customer_visits", "platform", messages)?.sections).toEqual([
      { field: "what", text: "Plain what" },
    ]);
  });

  it("reads only the plain texts when the store has no tracked-activity source", () => {
    const messages = messagesOf({
      general: { title: "General", title_ga: "General (GA)", what: "Plain what", caveats_platform: "Platform only" },
    });

    expect(resolveMetricEntry("general", undefined, messages)).toEqual({
      id: "general",
      title: "General",
      sections: [{ field: "what", text: "Plain what" }],
    });
  });

  it("resolves a title or a what that exists only as source variants", () => {
    const messages = messagesOf({ customer_visits: { title_ga: "Sign-ins", what_ga: "GA what" } });

    expect(resolveMetricEntry("customer_visits", "ga", messages)?.title).toBe("Sign-ins");
    expect(resolveMetricEntry("customer_visits", "platform", messages)).toBeUndefined();
  });

  it.each([
    ["no texts at all", {}],
    ["no title", { what: "What text", period: "Period text" }],
    ["no what", { title: "New orders", period: "Period text" }],
    ["an empty title", { title: "", what: "What text" }],
  ])("is absent for an entry with %s", (_case, entry) => {
    expect(resolveMetricEntry("new_orders", "ga", messagesOf({ new_orders: entry }))).toBeUndefined();
  });

  // Module messages sit under the two-letter code and English is the fallback, while the store runs a full culture.
  it("finds an entry only the English fallback has, on another culture", () => {
    const entry = resolveMetricEntry("new_orders", "ga", messagesOf({ new_orders: FULL_ENTRY }, "de-DE"));

    expect(entry?.title).toBe("New orders");
  });
});

describe("pageMetricEntries", () => {
  it.each(Object.keys(METRIC_PAGES) as MetricPageType[])("puts the general rules first on the %s page", (page) => {
    expect(pageMetricEntries(page, { source: "ga" })[0]).toBe("general");
  });

  it("explains every entry on at least one page", () => {
    const placed = new Set(Object.values(METRIC_PAGES).flatMap((items) => items.map((item) => item.entry)));

    expect(METRIC_ENTRY_IDS.filter((id) => !placed.has(id))).toEqual([]);
  });

  it("leaves out the figures of a block the page does not show", () => {
    const visibleBlocks = new Set(["new_orders", "my_customers", "orders"]);

    expect(pageMetricEntries("dashboard", { visibleBlocks, source: "ga" })).toEqual([
      "general",
      "new_orders",
      "my_customers",
      "recent_orders",
    ]);
  });

  it("keeps every figure on a page without a layout", () => {
    expect(pageMetricEntries("reporting", {})).toEqual([
      "general",
      "reporting_sales",
      "reporting_orders",
      "reporting_aov",
      "reporting_month_to_date",
      "reporting_vs_last_year",
    ]);
  });

  it("explains the dashboard's activity widget with the tracked figures it shows, while a source exists", () => {
    const visibleBlocks = new Set(["my_activity"]);

    expect(pageMetricEntries("dashboard", { visibleBlocks, source: "ga" })).toEqual([
      "general",
      "customer_searches",
      "customer_product_views",
      "customer_visits",
    ]);
    expect(pageMetricEntries("dashboard", { visibleBlocks })).toEqual(["general"]);
    expect(pageMetricEntries("dashboard", { visibleBlocks: new Set(), source: "platform" })).toEqual(["general"]);
  });

  it("leaves out the tracked figures without a tracked-activity source", () => {
    expect(pageMetricEntries("activities", { source: "platform" })).toEqual([
      "general",
      "activity_counts",
      "customer_searches",
      "customer_product_views",
      "customer_visits",
    ]);
    expect(pageMetricEntries("activities", {})).toEqual(["general", "activity_counts"]);
  });

  // A block id that matches nothing would leave its figures out of the glossary for good.
  it.each([
    ["dashboard", [...dashboardBlocks, tasksBlock, documentsBlock]],
    ["customer_profile", [...customerProfileBlocks, couponsBlock, customerActivityBlock]],
  ] as const)("gates the %s figures on blocks that page can hold", (page, blocks) => {
    const ids = new Set(blocks.map((block) => block.id));
    const gating = METRIC_PAGES[page].flatMap((item) => ("block" in item ? [item.block] : []));

    expect(gating.filter((block) => !ids.has(block))).toEqual([]);
  });
});

describe("metricSource", () => {
  it("is the platform's own store or Google Analytics, as the backend picks", () => {
    expect(metricSource()).toBe("ga");

    config.platform = true;
    expect(metricSource()).toBe("platform");
  });

  it("is none when the hub leaves its tracked figures out", () => {
    config.analytics = false;

    expect(metricSource()).toBeUndefined();
  });
});
