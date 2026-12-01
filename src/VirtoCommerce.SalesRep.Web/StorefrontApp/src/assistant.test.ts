import { describe, expect, it } from "vitest";
import { createI18n } from "vue-i18n";
import { ASSISTANT_GOAL_LABEL_KEYS, ASSISTANT_GOALS, assistantConfidenceLabelKey, assistantFigure } from "./assistant";
import enMessages from "./locales/en.json";
import { METRIC_ENTRY_IDS } from "./metric-dictionary";

const i18n = createI18n({ legacy: false, locale: "en", messages: { en: enMessages } });

// The contract's figure ids (assistant-contract.md) and the dictionary entry each one explains, if any.
const EXPECTED_ENTRIES: [string, string | undefined][] = [
  ["customers", "my_customers"],
  ["assigned", undefined],
  ["order_count", "reporting_orders"],
  ["order_total", "reporting_sales"],
  ["average_order_value", "avg_order_value"],
  ["largest_order", undefined],
  ["last_order", "customers_last_order"],
  ["order_gap", undefined],
  ["ytd_vs_last_year", undefined],
  ["visits", undefined],
  ["searches", "customer_searches"],
  ["search_no_results", "customer_searches"],
  ["product_views", "customer_product_views"],
  ["open_cart", "active_carts"],
  ["overdue_tasks", "overdue_tasks"],
];

describe("assistant figures", () => {
  it.each(EXPECTED_ENTRIES)("maps %s to the dictionary entry %s", (id, entry) => {
    expect(assistantFigure(id)?.entry).toBe(entry);
  });

  it.each(EXPECTED_ENTRIES)("labels %s with an English text of its own", (id) => {
    const labelKey = assistantFigure(id)?.labelKey ?? "";

    expect(i18n.global.te(labelKey)).toBe(true);
  });

  it("points only at entries the dictionary has", () => {
    const entries = EXPECTED_ENTRIES.flatMap(([id]) => assistantFigure(id)?.entry ?? []);

    expect(entries.filter((entry) => !(METRIC_ENTRY_IDS as readonly string[]).includes(entry))).toEqual([]);
  });

  // The server may add a figure before the plugin knows it, and the id is a model-chosen string.
  it.each(["new_metric", "constructor", "__proto__", "toString", ""])("does not resolve %j", (id) => {
    expect(assistantFigure(id)).toBeUndefined();
  });
});

describe("assistant goals and confidence", () => {
  it.each(ASSISTANT_GOALS)("labels the goal %s", (goal) => {
    expect(i18n.global.te(ASSISTANT_GOAL_LABEL_KEYS[goal])).toBe(true);
  });

  it.each(["low", "medium", "high"])("labels the confidence %s in words", (confidence) => {
    expect(i18n.global.te(assistantConfidenceLabelKey(confidence) ?? "")).toBe(true);
  });

  it.each(["unknown", "constructor", ""])("has no label for the confidence %j", (confidence) => {
    expect(assistantConfidenceLabelKey(confidence)).toBeUndefined();
  });
});
