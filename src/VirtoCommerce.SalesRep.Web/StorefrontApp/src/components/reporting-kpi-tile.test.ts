import { mount } from "@vue/test-utils";
import { describe, expect, it, vi } from "vitest";
import ReportingKpiTile from "./reporting-kpi-tile.vue";
import type { MetricEntryIdType } from "../metric-dictionary";

vi.mock("vue-i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));

function mountTile(metric?: MetricEntryIdType) {
  return mount(ReportingKpiTile, {
    props: { label: "Sales · Current year", value: "$1.2K", metric },
    global: {
      stubs: {
        MetricHint: { name: "MetricHint", props: ["entry", "label"], template: "<span />" },
        ReportingChangeBadge: true,
      },
    },
  });
}

describe("ReportingKpiTile", () => {
  it("explains its figure with a hint named after the tile's own label", () => {
    const hint = mountTile("reporting_sales").getComponent({ name: "MetricHint" });

    expect(hint.props()).toEqual({ entry: "reporting_sales", label: "Sales · Current year" });
  });

  it("has no hint without a dictionary entry", () => {
    expect(mountTile().findComponent({ name: "MetricHint" }).exists()).toBe(false);
  });
});
