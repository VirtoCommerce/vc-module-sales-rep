import { ApolloClient, ApolloLink, InMemoryCache, Observable } from "@apollo/client/core";
import { provideApolloClient } from "@vue/apollo-composable";
import { enableAutoUnmount, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { nextTick } from "vue";
import { createWrapperFactory } from "@vc-frontend/core/testing";
import { SalesRepCustomerActivitySummaryDocument } from "../api/graphql/types";
import { DASHBOARD_ROUTE_NAME } from "../constants";
import CustomerProfile from "./customer-profile.vue";

const state = await vi.hoisted(async () => {
  const { ref } = await import("vue");
  return {
    customer: ref<Record<string, unknown> | undefined>(undefined),
    loading: ref(false),
    failed: ref(false),
    notFound: ref(false),
  };
});

vi.mock("../composables/useSalesRepCustomer", () => ({
  useSalesRepCustomer: () => ({
    customer: state.customer,
    loading: state.loading,
    failed: state.failed,
    notFound: state.notFound,
  }),
}));
// The gate the page hands the widgets: their statistics queries run only while it holds.
const widgets = vi.hoisted(() => ({ settled: undefined as { value: boolean } | undefined }));

vi.mock("../composables/useSalesRepCustomerWidgets", async () => {
  const { ref } = await import("vue");
  return {
    useSalesRepCustomerWidgets: (visibility: { settled: { value: boolean } }) => {
      widgets.settled = visibility.settled;
      return { cards: ref([]) };
    },
  };
});
vi.mock("@vc-frontend/core", async (importOriginal) => {
  const { computed, unref } = await import("vue");
  return {
    ...(await importOriginal<Record<string, unknown>>()),
    useBreadcrumbs: (sources: unknown) =>
      computed(() => (typeof sources === "function" ? (sources as () => IBreadcrumb[])() : unref(sources))),
    usePageHead: vi.fn(),
  };
});

const createWrapper = createWrapperFactory(mount, CustomerProfile, {
  props: { organizationId: "org-1" },
  global: {
    renderStubDefaultSlot: false,
    stubs: {
      VcBreadcrumbs: { props: ["items"], template: '<nav class="crumbs" />' },
      VcEmptyView: true,
      VcButton: true,
      VcTypography: true,
      VcImage: true,
      VcIcon: true,
      LayoutSurface: true,
      MetricGlossary: { name: "MetricGlossary", props: ["page", "layout", "hiddenEntries"], template: "<div />" },
    },
  },
});

const emptyView = (wrapper: ReturnType<typeof createWrapper>) => wrapper.find("vc-empty-view-stub");

// The activity widget's own request fills this cache; the page may only read it.
const requests = vi.fn();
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

function writeActivitySummary(isAnalyticsAvailable: boolean): void {
  client.writeQuery({
    query: SalesRepCustomerActivitySummaryDocument,
    variables: { organizationId: "org-1", storeId: "test-store", cultureName: "en-US" },
    data: {
      salesRepCustomerActivitySummary: {
        createdOn: null,
        lastWebLogin: null,
        visitsCount: 0,
        lastSearchTerm: "",
        lastSearchedDate: null,
        isAnalyticsAvailable,
        lastViewedDate: null,
        lastViewedProduct: { code: "SKU-1", productId: "p1", name: "Gloves" },
      },
    },
  });
}

async function settle(): Promise<void> {
  await nextTick();
  await new Promise((resolve) => setTimeout(resolve));
  await nextTick();
}

beforeEach(() => {
  state.customer.value = undefined;
  state.loading.value = false;
  state.failed.value = false;
  state.notFound.value = false;
  widgets.settled = undefined;
  requests.mockClear();
  return client.clearStore();
});

describe("CustomerProfile states", () => {
  it("links the hub breadcrumb to the Sales Rep dashboard", () => {
    const wrapper = createWrapper();

    // findComponent by selector is typed as WrapperLike, which exposes no props.
    const stub = wrapper.findComponent("nav.crumbs") as unknown as { props: (key: string) => IBreadcrumb[] };
    const items = stub.props("items");
    const hub = items.find((item) => item.title === "sales_rep.hub.title");

    expect(hub?.route).toEqual({ name: DASHBOARD_ROUTE_NAME });
  });

  // The glossary leaves out the figures of hidden blocks, so it must read the very layout the surface renders.
  it("hands the glossary the layout the surface renders", () => {
    state.customer.value = { organizationId: "org-1", organizationName: "Acme" };

    const wrapper = createWrapper();
    const glossary = wrapper.getComponent({ name: "MetricGlossary" });

    expect(glossary.props("page")).toBe("customer_profile");
    expect(glossary.props("layout")).toBe(wrapper.getComponent({ name: "LayoutSurface" }).props("layout"));
  });

  it("shows the profile once the customer resolved", () => {
    state.customer.value = { organizationId: "org-1", organizationName: "Acme" };

    const wrapper = createWrapper();

    expect(emptyView(wrapper).exists()).toBe(false);
    expect(wrapper.find("layout-surface-stub").exists()).toBe(true);
  });

  it("words an unserved or unknown organization as not found", () => {
    state.notFound.value = true;

    const wrapper = createWrapper();

    expect(emptyView(wrapper).attributes("text")).toBe("sales_rep.customer_profile.not_found");
    expect(emptyView(wrapper).attributes("variant")).toBe("empty");
  });

  // A server failure used to land in the not-found view, telling the rep this customer isn't theirs.
  it("words a failed read as a load failure, not as not found", () => {
    state.failed.value = true;

    const wrapper = createWrapper();

    expect(emptyView(wrapper).attributes("text")).toBe("sales_rep.customer_profile.load_failed");
    expect(emptyView(wrapper).attributes("variant")).toBe("error");
    expect(wrapper.find("layout-surface-stub").exists()).toBe(false);
  });
});

// No surface renders for a customer that failed to load or is not the rep's, so their cards' figures are never
// asked for either.
describe("CustomerProfile statistics", () => {
  it("are asked for once the layout settled and the customer resolved", () => {
    state.customer.value = { organizationId: "org-1", organizationName: "Acme" };

    createWrapper();

    expect(widgets.settled?.value).toBe(true);
  });

  // The read decides whether the organization is the rep's, so nothing is asked for an unserved or unknown one.
  it("are held back while the customer is still loading", () => {
    state.loading.value = true;

    createWrapper();

    expect(widgets.settled?.value).toBe(false);
  });

  it("are held back for a customer that failed to load", () => {
    state.failed.value = true;

    createWrapper();

    expect(widgets.settled?.value).toBe(false);
  });

  it("are held back for a customer that is not found", () => {
    state.notFound.value = true;

    createWrapper();

    expect(widgets.settled?.value).toBe(false);
  });
});

describe("CustomerProfile glossary", () => {
  it("leaves the tracked figures out once the activity widget reports analytics unavailable", async () => {
    state.customer.value = { organizationId: "org-1", organizationName: "Acme" };
    writeActivitySummary(false);

    const wrapper = createWrapper();
    await settle();

    expect(wrapper.getComponent({ name: "MetricGlossary" }).props("hiddenEntries")).toEqual([
      "customer_visits",
      "customer_searches",
      "customer_product_views",
    ]);
    expect(requests).not.toHaveBeenCalled();
  });

  it("keeps them while analytics is available, or before the widget has answered", async () => {
    state.customer.value = { organizationId: "org-1", organizationName: "Acme" };

    const wrapper = createWrapper();
    const hiddenEntries = () => wrapper.getComponent({ name: "MetricGlossary" }).props("hiddenEntries");
    await settle();

    expect(hiddenEntries()).toEqual([]);

    writeActivitySummary(true);
    await settle();

    expect(hiddenEntries()).toEqual([]);
    expect(requests).not.toHaveBeenCalled();
  });
});
