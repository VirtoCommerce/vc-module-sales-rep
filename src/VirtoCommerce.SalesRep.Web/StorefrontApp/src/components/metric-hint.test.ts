import { mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { createI18n } from "vue-i18n";
import MetricHint from "./metric-hint.vue";
import type { MetricEntryIdType } from "../metric-dictionary";

const config = vi.hoisted(() => ({ platform: false }));
vi.mock("../composables/useSalesRepsConfig", () => ({
  isSalesRepAnalyticsEnabled: () => true,
  isTrackedActivityFromPlatform: () => config.platform,
}));

const UI = {
  hint_label: "What “{title}” means",
  sections: { what: "What is counted", freshness: "How fresh", reading: "How to read it" },
};

function mountHint(entry: MetricEntryIdType, entries: Record<string, Record<string, string>>) {
  const i18n = createI18n({
    legacy: false,
    locale: "en",
    messages: { en: { sales_rep: { metrics: { ui: UI, entries } } } },
    missingWarn: false,
    fallbackWarn: false,
  });

  return mount(MetricHint, {
    props: { entry },
    global: {
      plugins: [i18n],
      stubs: {
        // The panel's role and name are props of the real popover, and its trigger gets the kit's trigger props.
        VcPopover: {
          name: "VcPopover",
          props: ["role", "ariaLabel"],
          emits: ["closed"],
          template:
            "<div><slot :trigger-props=\"{ 'aria-haspopup': 'dialog' }\" /><slot name=\"content\" :close=\"() => $emit('closed')\" /></div>",
        },
        VcButton: {
          props: ["ariaLabel", "icon"],
          template: '<button type="button" :aria-label="ariaLabel" />',
        },
        VcDialog: { template: "<div><slot /></div>" },
        VcDialogHeader: { name: "VcDialogHeader", emits: ["close"], template: '<h2 class="header"><slot /></h2>' },
        VcDialogContent: { template: "<div><slot /></div>" },
      },
    },
  });
}

beforeEach(() => {
  config.platform = false;
});

describe("MetricHint", () => {
  it("opens a dialog named after the figure from a button that names it too", () => {
    const wrapper = mountHint("orders_ytd", { orders_ytd: { title: "Orders placed · YTD", what: "Every order." } });
    const button = wrapper.get("button");

    expect(button.attributes("type")).toBe("button");
    expect(button.attributes("aria-label")).toBe("What “Orders placed · YTD” means");
    expect(button.attributes("aria-haspopup")).toBe("dialog");
    expect(wrapper.getComponent({ name: "VcPopover" }).props()).toEqual({
      role: "dialog",
      ariaLabel: "Orders placed · YTD",
    });
  });

  it("shows the title once, then each section under its heading", () => {
    const wrapper = mountHint("orders_ytd", {
      orders_ytd: { title: "Orders placed · YTD", reading: "Compare with last year.", what: "Every order." },
    });

    expect(wrapper.findAll(".header").map((header) => header.text())).toEqual(["Orders placed · YTD"]);
    expect(wrapper.findAll("dt").map((heading) => heading.text())).toEqual(["What is counted", "How to read it"]);
    expect(wrapper.findAll("dd").map((text) => text.text())).toEqual(["Every order.", "Compare with last year."]);
  });

  it("reads the texts written for the store's tracked-activity source", () => {
    config.platform = true;
    const wrapper = mountHint("customer_visits", {
      customer_visits: { title: "Visits", what_ga: "Sign-ins.", what_platform: "Sessions.", freshness_ga: "48 hours." },
    });

    expect(wrapper.findAll("dd").map((text) => text.text())).toEqual(["Sessions."]);
  });

  it("closes from the dialog's own close button", async () => {
    const wrapper = mountHint("orders_ytd", { orders_ytd: { title: "Orders placed · YTD", what: "Every order." } });

    await wrapper.getComponent({ name: "VcDialogHeader" }).vm.$emit("close");

    expect(wrapper.getComponent({ name: "VcPopover" }).emitted("closed")).toHaveLength(1);
  });

  it.each([
    ["has no texts", {}],
    ["has a title but no what", { orders_ytd: { title: "Orders placed · YTD" } }],
    ["has a what but no title", { orders_ytd: { what: "Every order." } }],
  ])("renders nothing at all for an entry that %s", (_case, entries) => {
    const wrapper = mountHint("orders_ytd", entries);

    expect(wrapper.find("button").exists()).toBe(false);
    expect(wrapper.html()).toBe("<!--v-if-->");
  });
});
