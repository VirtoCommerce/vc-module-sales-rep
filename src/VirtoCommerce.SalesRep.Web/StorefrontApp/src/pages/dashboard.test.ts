import { mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import Dashboard from "./dashboard.vue";

const state = await vi.hoisted(async () => {
  const { ref } = await import("vue");
  return { overdueCount: ref(0), overdueFetchPolicy: vi.fn() };
});

vi.mock("vue-i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));
vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  useLayout: () => ({ visibleIn: () => [] }),
}));
vi.mock("../composables/useSalesRepDashboardWidgets", async () => {
  const { ref } = await import("vue");
  return { useSalesRepDashboardWidgets: () => ({ cards: ref([]) }) };
});
vi.mock("../composables/useSalesRepOverdueTaskCount", () => ({
  useSalesRepOverdueTaskCount: (fetchPolicy?: string) => {
    state.overdueFetchPolicy(fetchPolicy);
    return { overdueCount: state.overdueCount };
  },
}));

function mountPage() {
  return mount(Dashboard, {
    global: {
      stubs: {
        VcTypography: true,
        LayoutSurface: true,
        MetricGlossary: { name: "MetricGlossary", props: ["page", "layout", "hidden"], template: "<div />" },
      },
    },
  });
}

beforeEach(() => {
  state.overdueCount.value = 0;
  state.overdueFetchPolicy.mockClear();
});

describe("Dashboard glossary", () => {
  // The tasks widget hides its overdue notice at zero, so the glossary must not explain it then.
  it("lists the overdue tasks only while the tasks widget shows its notice", async () => {
    const wrapper = mountPage();
    const glossary = () => wrapper.getComponent({ name: "MetricGlossary" });

    expect(glossary().props("hidden")).toEqual(["overdue_tasks"]);

    state.overdueCount.value = 3;
    await wrapper.vm.$nextTick();

    expect(glossary().props("hidden")).toEqual([]);
  });

  it("reads the count the tasks widget fetched, without a request of its own", () => {
    mountPage();

    expect(state.overdueFetchPolicy).toHaveBeenCalledWith("cache-only");
  });
});
