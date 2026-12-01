import { ApolloClient, ApolloLink, InMemoryCache, Observable } from "@apollo/client/core";
import { provideApolloClient } from "@vue/apollo-composable";
import { enableAutoUnmount, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { nextTick } from "vue";
import { SalesRepOverdueTaskCountDocument } from "../api/graphql/types";
import { startOfLocalDayIso } from "../tasks";
import Dashboard from "./dashboard.vue";

vi.mock("vue-i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));
vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  useLayout: () => ({ visibleIn: () => [] }),
}));
vi.mock("../composables/useSalesRepDashboardWidgets", async () => {
  const { ref } = await import("vue");
  return { useSalesRepDashboardWidgets: () => ({ cards: ref([]) }) };
});

// Any request the page makes on its own lands here: the tasks widget is the only one that fetches the count.
const requests = vi.fn();
// No deduplication: a request left pending by one test must not absorb the next one's.
const client = new ApolloClient({
  cache: new InMemoryCache(),
  queryDeduplication: false,
  link: new ApolloLink((operation) => {
    requests(operation.operationName);
    return new Observable(() => {});
  }),
});
provideApolloClient(client);
enableAutoUnmount(afterEach);

function writeOverdueCount(totalCount: number): void {
  client.writeQuery({
    query: SalesRepOverdueTaskCountDocument,
    variables: { today: startOfLocalDayIso() },
    data: { overdue: { totalCount } },
  });
}

function mountPage() {
  return mount(Dashboard, {
    global: {
      stubs: {
        VcTypography: true,
        LayoutSurface: true,
        MetricGlossary: { name: "MetricGlossary", props: ["page", "layout", "hiddenEntries"], template: "<div />" },
      },
    },
  });
}

async function settle(): Promise<void> {
  await nextTick();
  await new Promise((resolve) => setTimeout(resolve));
  await nextTick();
}

beforeEach(async () => {
  requests.mockClear();
  await client.clearStore();
});

describe("Dashboard glossary", () => {
  it("lists the overdue tasks only while the tasks widget has an overdue count to show", async () => {
    const wrapper = mountPage();
    const hiddenEntries = () => wrapper.getComponent({ name: "MetricGlossary" }).props("hiddenEntries");

    await settle();
    expect(hiddenEntries()).toEqual(["overdue_tasks"]);

    writeOverdueCount(3);
    await settle();
    expect(hiddenEntries()).toEqual([]);

    writeOverdueCount(0);
    await settle();
    expect(hiddenEntries()).toEqual(["overdue_tasks"]);
  });

  it("follows the count the tasks widget fetched, without a request of its own", async () => {
    writeOverdueCount(2);
    const wrapper = mountPage();
    await settle();

    expect(wrapper.getComponent({ name: "MetricGlossary" }).props("hiddenEntries")).toEqual([]);
    expect(requests).not.toHaveBeenCalled();
  });
});
