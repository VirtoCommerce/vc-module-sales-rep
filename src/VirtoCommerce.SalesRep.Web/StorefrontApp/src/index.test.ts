import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  CUSTOMER_PROFILE_LAYOUT_SCOPE,
  DASHBOARD_LAYOUT_SCOPE,
  DASHBOARD_ROUTE_NAME,
  HUB_HEADER_LINK_ID,
} from "./constants";
import type { MenuType } from "@vc-frontend/core";
import type { DeepPartial } from "utility-types";

const config = vi.hoisted(() => ({
  analyticsEnabled: true,
  assistantEnabled: true,
  couponsEnabled: true,
  isSalesRep: true,
}));
const mergeMenuSchema = vi.hoisted(() => vi.fn<(schema: DeepPartial<MenuType>) => void>());
// Block ids init() registered, per scope.
const registered = vi.hoisted(() => new Map<string, string[]>());

vi.mock("./composables/useSalesRepsConfig", () => ({
  isSalesRepsEnabled: () => true,
  isSalesRepUser: () => config.isSalesRep,
  isSalesRepTasksEnabled: () => false,
  isSalesRepAnalyticsEnabled: () => config.analyticsEnabled,
  isSalesRepCouponsEnabled: () => config.couponsEnabled,
  isSalesRepAssistantEnabled: () => config.assistantEnabled,
}));

// init() adds routes, merges its locales into the host's i18n, registers its blocks into the host's layout
// registry and its header links into the host's menus, so all of these have to exist.
vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  globals: {
    storeId: "test-store",
    cultureName: "en-US",
    router: { addRoute: vi.fn() },
    i18n: { global: { locale: "en", getLocaleMessage: () => ({}), setLocaleMessage: vi.fn() } },
  },
  registerBlock: (scope: string, block: { id: string }) => {
    registered.set(scope, [...(registered.get(scope) ?? []), block.id]);
  },
  useNavigations: () => ({ mergeMenuSchema, registerAccountSection: () => {} }),
}));

// init() registers once per module instance (the MF loader re-invokes the entry on HMR), so each case loads a fresh
// one and reads what that instance registered.
async function blocksAfterInit(): Promise<{ dashboard: string[]; profile: string[] }> {
  vi.resetModules();
  registered.clear();
  const { init } = await import("./index");

  init();

  return {
    dashboard: registered.get(DASHBOARD_LAYOUT_SCOPE) ?? [],
    profile: registered.get(CUSTOMER_PROFILE_LAYOUT_SCOPE) ?? [],
  };
}

async function profileBlocksAfterInit(): Promise<string[]> {
  return (await blocksAfterInit()).profile;
}

// The links a fresh init() merged into the desktop header icon row and the mobile main menu.
async function headerRowLinksAfterInit() {
  vi.resetModules();
  const { init } = await import("./index");

  init();

  const headers = mergeMenuSchema.mock.calls.map(([schema]) => schema.header);
  return {
    desktop: headers.flatMap((header) => header?.desktop?.main ?? []),
    mobile: headers.flatMap((header) => header?.mobile?.main ?? []),
  };
}

beforeEach(() => {
  config.analyticsEnabled = true;
  config.assistantEnabled = true;
  config.couponsEnabled = true;
  config.isSalesRep = true;
  mergeMenuSchema.mockClear();
});

// The customer activity widget shows tracked behaviour: it exists only while the analytics module does.
describe("plugin init: the customer activity widget", () => {
  it("is on the customer profile while the analytics module is installed and enabled", async () => {
    expect(await profileBlocksAfterInit()).toContain("customer_activity");
  });

  it("is not on the customer profile without the analytics module", async () => {
    config.analyticsEnabled = false;

    const blocks = await profileBlocksAfterInit();

    expect(blocks).not.toContain("customer_activity");
    expect(blocks.length).toBeGreaterThan(0);
  });
});

// The coupons widget (VCST-6158) reads vc-module-marketing: it exists only while that module does.
describe("plugin init: the coupons widget", () => {
  it("is on the customer profile while the marketing module is installed", async () => {
    expect(await profileBlocksAfterInit()).toContain("coupons");
  });

  it("is not on the customer profile without the marketing module", async () => {
    config.couponsEnabled = false;

    const blocks = await profileBlocksAfterInit();

    expect(blocks).not.toContain("coupons");
    expect(blocks.length).toBeGreaterThan(0);
  });
});

// The assistant (VCST-7003) costs money per answer: without the store setting and the permission it is not registered,
// so nothing renders and nothing can send its request.
describe("plugin init: the assistant widget", () => {
  it("is on the dashboard and the customer profile while the setting is on and the rep holds the permission", async () => {
    const { dashboard, profile } = await blocksAfterInit();

    expect(dashboard).toContain("assistant");
    expect(profile).toContain("assistant");
  });

  it("is on neither surface while the setting is off or the permission is missing", async () => {
    config.assistantEnabled = false;

    const { dashboard, profile } = await blocksAfterInit();

    expect(dashboard).not.toContain("assistant");
    expect(profile).not.toContain("assistant");
    expect(dashboard.length).toBeGreaterThan(0);
    expect(profile.length).toBeGreaterThan(0);
  });
});

// The host does not filter the header icon row by permissions, so init() adds the hub link only for reps.
describe("plugin init: the Sales Rep Hub header link", () => {
  it("opens the hub dashboard from the header icon row, ahead of Bulk order, and the mobile menu", async () => {
    const { desktop, mobile } = await headerRowLinksAfterInit();
    const hubLink = { id: HUB_HEADER_LINK_ID, route: { name: DASHBOARD_ROUTE_NAME } };

    expect(desktop).toMatchObject([hubLink]);
    expect(mobile).toMatchObject([hubLink]);
    // Only the desktop row sorts by priority, and Bulk order, its first host item, has 0.
    expect(desktop[0].priority).toBeLessThan(0);
  });

  it("is not added for a user without the Sales Rep role", async () => {
    config.isSalesRep = false;

    expect(await headerRowLinksAfterInit()).toEqual({ desktop: [], mobile: [] });
    // init() did run: the Corporate "Sales reps" link is merged for every user.
    expect(mergeMenuSchema).toHaveBeenCalled();
  });
});
