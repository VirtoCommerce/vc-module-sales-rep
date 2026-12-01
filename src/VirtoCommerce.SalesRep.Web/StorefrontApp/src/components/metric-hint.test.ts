import { mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { createI18n } from "vue-i18n";
import MetricEntryModal from "./metric-entry-modal.vue";
import MetricHint from "./metric-hint.vue";
import type { MetricEntryIdType, MetricEntryType } from "../metric-dictionary";
import type { Component } from "vue";

const config = vi.hoisted(() => ({ platform: false }));
vi.mock("../composables/useSalesRepsConfig", () => ({
  isSalesRepAnalyticsEnabled: () => true,
  isTrackedActivityFromPlatform: () => config.platform,
}));

const modal = vi.hoisted(() => ({ openModal: vi.fn() }));
vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  useModal: () => ({ openModal: modal.openModal }),
}));

type OpenedModalType = {
  component: Component;
  props: { entry: MetricEntryType; label: string };
  triggerElement?: HTMLElement;
};

const UI = {
  hint_label: "What “{title}” means",
  sections: { what: "What is counted", freshness: "How fresh", reading: "How to read it" },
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

function mountHint(entry: MetricEntryIdType, entries: Record<string, Record<string, string>>, label = "Row label") {
  return mount(MetricHint, {
    props: { entry, label },
    global: {
      plugins: [createI18nWith(entries)],
      stubs: {
        // The real button passes the attributes it does not declare (aria-haspopup) on to the native button.
        VcButton: {
          props: ["ariaLabel", "icon"],
          emits: ["click"],
          template: '<button type="button" :aria-label="ariaLabel" @click="$emit(\'click\', $event)" />',
        },
      },
    },
  });
}

async function open(wrapper: ReturnType<typeof mountHint>): Promise<OpenedModalType> {
  await wrapper.get("button").trigger("click");
  return modal.openModal.mock.calls.at(-1)?.[0] as OpenedModalType;
}

function mountOpened(opened: OpenedModalType) {
  return mount(opened.component, {
    props: opened.props,
    global: {
      plugins: [createI18nWith({})],
      stubs: {
        VcModal: {
          props: ["title"],
          template: '<div role="dialog" :aria-label="title"><h2 class="header">{{ title }}</h2><slot /></div>',
        },
        VcTypography: { props: ["tag", "variant"], template: '<component :is="tag"><slot /></component>' },
      },
    },
  });
}

beforeEach(() => {
  config.platform = false;
  modal.openModal.mockClear();
});

describe("MetricHint", () => {
  it("is a button named after its own row that announces a dialog", () => {
    const wrapper = mountHint("customer_visits", { customer_visits: { title: "Total visits", what: "Sign-ins." } });
    const button = wrapper.get("button");

    expect(button.attributes("type")).toBe("button");
    expect(button.attributes("aria-label")).toBe("What “Row label” means");
    expect(button.attributes("aria-haspopup")).toBe("dialog");
  });

  // "Last web login" and "Total visits" share the visits entry, and one widget must not hold two buttons of one name.
  it("names two rows that share an entry apart, while both open that entry", async () => {
    const entries = { customer_visits: { title: "Total visits", what: "Sign-ins." } };
    const lastLogin = mountHint("customer_visits", entries, "Last web login");
    const visits = mountHint("customer_visits", entries, "Total visits");

    expect(lastLogin.get("button").attributes("aria-label")).toBe("What “Last web login” means");
    expect(visits.get("button").attributes("aria-label")).toBe("What “Total visits” means");
    expect((await open(lastLogin)).props).toMatchObject({ entry: { title: "Total visits" }, label: "Last web login" });
    expect((await open(visits)).props).toMatchObject({ entry: { title: "Total visits" }, label: "Total visits" });
  });

  it("opens the entry in a modal through the host's stack, which hands focus back to the button", async () => {
    const wrapper = mountHint("orders_ytd", { orders_ytd: { title: "Orders placed · YTD", what: "Every order." } });

    const opened = await open(wrapper);

    expect(modal.openModal).toHaveBeenCalledTimes(1);
    expect(opened.component).toBe(MetricEntryModal);
    expect(opened.props.entry).toEqual({
      id: "orders_ytd",
      title: "Orders placed · YTD",
      sections: [{ field: "what", text: "Every order." }],
    });
    expect(opened.triggerElement).toBe(wrapper.get("button").element);
  });

  it("reads the texts written for the store's tracked-activity source", async () => {
    config.platform = true;
    const wrapper = mountHint("customer_visits", {
      customer_visits: { title: "Visits", what_ga: "Sign-ins.", what_platform: "Sessions.", freshness_ga: "48 hours." },
    });

    expect((await open(wrapper)).props.entry.sections).toEqual([{ field: "what", text: "Sessions." }]);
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

describe("MetricEntryModal", () => {
  const ytd = {
    orders_ytd: { title: "Orders placed · YTD", reading: "Compare with last year.", what: "Every order." },
  };

  it("is named by the row it was opened from, then shows each section under its heading", async () => {
    const dialog = mountOpened(await open(mountHint("orders_ytd", ytd, "Orders placed · YTD")));

    expect(dialog.get('[role="dialog"]').attributes("aria-label")).toBe("Orders placed · YTD");
    expect(dialog.findAll(".header").map((header) => header.text())).toEqual(["Orders placed · YTD"]);
    // The row reads as the entry, so the entry title would only repeat the dialog's.
    expect(dialog.find("h3").exists()).toBe(false);
    expect(dialog.findAll("dt").map((heading) => heading.text())).toEqual(["What is counted", "How to read it"]);
    expect(dialog.findAll("dd").map((text) => text.text())).toEqual(["Every order.", "Compare with last year."]);
  });

  it("names the entry under the row's label when the two read differently", async () => {
    const entries = { customer_visits: { title: "Total visits", what: "Sign-ins." } };
    const dialog = mountOpened(await open(mountHint("customer_visits", entries, "Last web login")));

    expect(dialog.get('[role="dialog"]').attributes("aria-label")).toBe("Last web login");
    expect(dialog.get("h3").text()).toBe("Total visits");
  });
});
