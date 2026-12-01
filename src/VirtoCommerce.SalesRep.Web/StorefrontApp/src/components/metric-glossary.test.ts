import { mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ref } from "vue";
import { createI18n } from "vue-i18n";
import MetricGlossary from "./metric-glossary.vue";
import type { MetricPageType } from "../metric-dictionary";

const config = vi.hoisted(() => ({ analytics: true }));
vi.mock("../composables/useSalesRepsConfig", () => ({
  isSalesRepAnalyticsEnabled: () => config.analytics,
  isTrackedActivityFromPlatform: () => false,
}));

const UI = {
  glossary_button: "What do these figures mean?",
  glossary_title: "What the figures mean",
  sections: { what: "What is counted", period: "Period" },
};

const ENTRIES = {
  general: { title: "General", what: "General what." },
  new_orders: { title: "New orders", what: "New orders what.", period: "Seven days." },
  my_customers: { title: "My customers", what: "My customers what." },
  recent_orders: { title: "Recent orders", what: "Recent orders what." },
  activity_counts: { title: "Activity counts", what: "Counts what." },
  customer_searches: { title: "Searches", what: "Searches what." },
};

function mountGlossary(
  props: { page: MetricPageType; layout?: { visibleIn: (region: string) => readonly string[] } },
  entries: Record<string, Record<string, string>> = ENTRIES,
) {
  const i18n = createI18n({
    legacy: false,
    locale: "en",
    messages: { en: { sales_rep: { metrics: { ui: UI, entries } } } },
    missingWarn: false,
    fallbackWarn: false,
  });

  return mount(MetricGlossary, {
    props,
    global: {
      plugins: [i18n],
      stubs: {
        VcButton: {
          emits: ["click"],
          template: '<button type="button" @click="$emit(\'click\', $event)"><slot /></button>',
        },
        // The real modal names itself with its title and lays its default slot out as the dialog's content.
        VcModal: {
          name: "VcModal",
          props: ["title"],
          emits: ["close"],
          template: '<div role="dialog" :aria-label="title"><h2>{{ title }}</h2><slot /></div>',
        },
      },
    },
  });
}

type WrapperType = ReturnType<typeof mountGlossary>;

const titles = (wrapper: WrapperType) => wrapper.findAll("h3").map((title) => title.text());

async function open(wrapper: WrapperType): Promise<void> {
  await wrapper.get("button").trigger("click");
}

beforeEach(() => {
  config.analytics = true;
});

describe("MetricGlossary", () => {
  it("opens a dialog with the page's entries in order, general rules first", async () => {
    const wrapper = mountGlossary({ page: "dashboard" });

    expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
    expect(wrapper.get("button").text()).toBe("What do these figures mean?");

    await open(wrapper);

    expect(wrapper.get('[role="dialog"]').attributes("aria-label")).toBe("What the figures mean");
    // Entries without texts in the messages (orders_week, top_sellers, ...) are skipped, not shown as raw keys.
    expect(titles(wrapper)).toEqual(["General", "New orders", "My customers", "Recent orders"]);
  });

  it("shows each entry's sections under their headings", async () => {
    const wrapper = mountGlossary({ page: "dashboard" });
    await open(wrapper);

    const newOrders = wrapper.findAll("section")[1];

    expect(newOrders.findAll("dt").map((heading) => heading.text())).toEqual(["What is counted", "Period"]);
    expect(newOrders.findAll("dd").map((text) => text.text())).toEqual(["New orders what.", "Seven days."]);
  });

  it("leaves out the figures of blocks the rep has hidden, and follows the layout as it changes", async () => {
    const visible = ref<Record<string, readonly string[]>>({ statistics: ["new_orders"], mainRight: ["orders"] });
    const wrapper = mountGlossary({
      page: "dashboard",
      layout: { visibleIn: (region) => visible.value[region] ?? [] },
    });
    await open(wrapper);

    expect(titles(wrapper)).toEqual(["General", "New orders", "Recent orders"]);

    visible.value = { statistics: ["my_customers"] };
    await wrapper.vm.$nextTick();

    expect(titles(wrapper)).toEqual(["General", "My customers"]);
  });

  it("leaves out the tracked figures when the store has no tracked-activity source", async () => {
    const tracked = mountGlossary({ page: "activities" });
    await open(tracked);

    expect(titles(tracked)).toEqual(["General", "Activity counts", "Searches"]);

    config.analytics = false;
    const untracked = mountGlossary({ page: "activities" });
    await open(untracked);

    expect(titles(untracked)).toEqual(["General", "Activity counts"]);
  });

  it("closes when the dialog does", async () => {
    const wrapper = mountGlossary({ page: "dashboard" });
    await open(wrapper);

    await wrapper.getComponent({ name: "VcModal" }).vm.$emit("close");

    expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
  });

  it("renders nothing on a page none of whose entries has texts", () => {
    const wrapper = mountGlossary({ page: "reporting" }, { new_orders: ENTRIES.new_orders });

    expect(wrapper.html()).toBe("<!--v-if-->");
  });
});
