import { mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ref } from "vue";
import { createI18n } from "vue-i18n";
import MetricGlossaryModal from "./metric-glossary-modal.vue";
import MetricGlossary from "./metric-glossary.vue";
import type { MetricEntryIdType, MetricEntryType, MetricPageType } from "../metric-dictionary";
import type { Component } from "vue";

const config = vi.hoisted(() => ({ analytics: true }));
vi.mock("../composables/useSalesRepsConfig", () => ({
  isSalesRepAnalyticsEnabled: () => config.analytics,
  isTrackedActivityFromPlatform: () => false,
}));

const modal = vi.hoisted(() => ({ openModal: vi.fn() }));
vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  useModal: () => ({ openModal: modal.openModal }),
}));

type OpenedModalType = {
  component: Component;
  props: { entries: MetricEntryType[] };
  triggerElement?: HTMLElement;
};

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
  overdue_tasks: { title: "Overdue tasks", what: "Overdue what." },
  activity_counts: { title: "Activity counts", what: "Counts what." },
  customer_searches: { title: "Searches", what: "Searches what." },
};

function createI18nWith(entries: Record<string, Record<string, string>>) {
  return createI18n({
    legacy: false,
    locale: "en",
    messages: { en: { sales_rep: { metrics: { ui: UI, entries } } } },
    missingWarn: false,
    fallbackWarn: false,
  });
}

function mountGlossary(
  props: {
    page: MetricPageType;
    layout?: { visibleIn: (region: string) => readonly string[] };
    hiddenEntries?: MetricEntryIdType[];
  },
  entries: Record<string, Record<string, string>> = ENTRIES,
) {
  return mount(MetricGlossary, {
    props,
    global: {
      plugins: [createI18nWith(entries)],
      stubs: {
        VcButton: {
          name: "VcButton",
          props: ["color", "variant"],
          emits: ["click"],
          // The real button passes the attributes it does not declare (aria-haspopup) on to the native button.
          template: '<button type="button" @click="$emit(\'click\', $event)"><slot /></button>',
        },
      },
    },
  });
}

type WrapperType = ReturnType<typeof mountGlossary>;

async function open(wrapper: WrapperType): Promise<OpenedModalType> {
  await wrapper.get("button").trigger("click");
  return modal.openModal.mock.calls.at(-1)?.[0] as OpenedModalType;
}

const titlesOf = (opened: OpenedModalType) => opened.props.entries.map((item) => item.title);

// What the host's modal stack renders: the component it was handed, with the props it was handed.
function mountOpened(opened: OpenedModalType) {
  return mount(opened.component, {
    props: opened.props,
    global: {
      plugins: [createI18nWith(ENTRIES)],
      stubs: {
        // The real modal names itself with its title and lays its default slot out as the dialog's content.
        VcModal: {
          props: ["title"],
          template: '<div role="dialog" :aria-label="title"><h2>{{ title }}</h2><slot /></div>',
        },
        // The kit's typography renders the tag it is given.
        VcTypography: { props: ["tag", "variant"], template: '<component :is="tag"><slot /></component>' },
      },
    },
  });
}

beforeEach(() => {
  config.analytics = true;
  modal.openModal.mockClear();
});

describe("MetricGlossary", () => {
  it("opens the glossary through the host's modal stack, which hands focus back to the button", async () => {
    const wrapper = mountGlossary({ page: "dashboard" });

    expect(wrapper.get("button").text()).toBe("What do these figures mean?");
    expect(modal.openModal).not.toHaveBeenCalled();

    const opened = await open(wrapper);

    expect(modal.openModal).toHaveBeenCalledTimes(1);
    expect(opened.component).toBe(MetricGlossaryModal);
    expect(opened.triggerElement).toBe(wrapper.get("button").element);
  });

  it("announces that the button opens a dialog", () => {
    expect(mountGlossary({ page: "dashboard" }).get("button").attributes("aria-haspopup")).toBe("dialog");
  });

  // The ghost button in the primary colour measured 2.02:1 in light mode.
  it("draws the button in a colour that keeps the text readable", () => {
    const button = mountGlossary({ page: "dashboard" }).getComponent({ name: "VcButton" });

    expect(button.props()).toEqual({ color: "secondary", variant: "ghost" });
  });

  it("lists the page's entries in order, general rules first", async () => {
    const opened = await open(mountGlossary({ page: "dashboard" }));

    // Entries without texts in the messages (orders_week, top_sellers, ...) are skipped, not shown as raw keys.
    expect(titlesOf(opened)).toEqual([
      "General",
      "New orders",
      "My customers",
      "Recent orders",
      "Overdue tasks",
      "Searches",
    ]);
  });

  it("leaves out the figures of blocks the rep has hidden, and follows the layout as it changes", async () => {
    const visible = ref<Record<string, readonly string[]>>({ statistics: ["new_orders"], mainRight: ["orders"] });
    const wrapper = mountGlossary({
      page: "dashboard",
      layout: { visibleIn: (region) => visible.value[region] ?? [] },
    });

    expect(titlesOf(await open(wrapper))).toEqual(["General", "New orders", "Recent orders"]);

    visible.value = { statistics: ["my_customers"] };
    await wrapper.vm.$nextTick();

    expect(titlesOf(await open(wrapper))).toEqual(["General", "My customers"]);
  });

  it("leaves out the figures the page has hidden for now, and lists them again once shown", async () => {
    const wrapper = mountGlossary({ page: "dashboard", hiddenEntries: ["overdue_tasks"] });

    expect(titlesOf(await open(wrapper))).toEqual([
      "General",
      "New orders",
      "My customers",
      "Recent orders",
      "Searches",
    ]);

    await wrapper.setProps({ hiddenEntries: [] });

    expect(titlesOf(await open(wrapper))).toContain("Overdue tasks");
  });

  it("leaves out the tracked figures when the store has no tracked-activity source", async () => {
    expect(titlesOf(await open(mountGlossary({ page: "activities" })))).toEqual([
      "General",
      "Activity counts",
      "Searches",
    ]);

    config.analytics = false;

    expect(titlesOf(await open(mountGlossary({ page: "activities" })))).toEqual(["General", "Activity counts"]);
  });

  it("renders nothing on a page none of whose entries has texts", () => {
    const wrapper = mountGlossary({ page: "reporting" }, { new_orders: ENTRIES.new_orders });

    expect(wrapper.html()).toBe("<!--v-if-->");
  });
});

describe("MetricGlossaryModal", () => {
  it("is named by the glossary title and shows each entry's sections under its own heading", async () => {
    const dialog = mountOpened(await open(mountGlossary({ page: "dashboard" })));

    expect(dialog.get('[role="dialog"]').attributes("aria-label")).toBe("What the figures mean");
    expect(dialog.findAll("h3").map((title) => title.text())).toEqual([
      "General",
      "New orders",
      "My customers",
      "Recent orders",
      "Overdue tasks",
      "Searches",
    ]);

    const newOrders = dialog.findAll("section")[1];

    expect(newOrders.findAll("dt").map((heading) => heading.text())).toEqual(["What is counted", "Period"]);
    expect(newOrders.findAll("dd").map((text) => text.text())).toEqual(["New orders what.", "Seven days."]);
  });
});
