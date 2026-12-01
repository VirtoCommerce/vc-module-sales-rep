import { flushPromises, mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { VcButton, VcTabSwitch } from "@vc-frontend/core";
import { createWrapperFactory } from "@vc-frontend/core/testing";
import SalesRepAssistant from "./sales-rep-assistant.vue";
import type { SalesRepAssistantAdviceQueryVariables } from "../api/graphql/types";

// The real composable runs here; only the network is replaced.
const client = vi.hoisted(() => ({
  query: vi.fn<(options: { variables: SalesRepAssistantAdviceQueryVariables }) => Promise<unknown>>(),
}));

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  graphqlClient: client,
}));

const createWrapper = createWrapperFactory(mount, SalesRepAssistant, {
  global: {
    components: { VcTabSwitch, VcButton },
    stubs: {
      VcAlert: { template: '<div class="vc-alert"><slot /></div>' },
      VcBadge: true,
      VcIcon: true,
      VcTooltip: true,
      VcLink: true,
      MetricHint: true,
      VcTypography: true,
    },
  },
});

const askButton = (wrapper: ReturnType<typeof createWrapper>) => wrapper.get('[data-test-id="assistant-ask-button"]');

beforeEach(() => {
  client.query.mockReset();
  client.query.mockResolvedValue({
    data: {
      salesRepAssistantAdvice: {
        status: "ok",
        goal: "win-back",
        generatedAt: "2026-12-01T09:30:00Z",
        isCached: false,
        activitySource: "platform",
        summary: "One customer stopped ordering.",
        recommendations: [],
        missingData: [],
      },
    },
  });
});

describe("SalesRepAssistant requests", () => {
  it("sends nothing when it mounts or when the goal changes", async () => {
    const wrapper = createWrapper({ props: { organizationId: "org-1" } });

    await wrapper.findAll('[role="group"] button')[2].trigger("click");
    await flushPromises();

    expect(client.query).not.toHaveBeenCalled();
  });

  it("asks once for the picked goal and this customer when the button is pressed", async () => {
    const wrapper = createWrapper({ props: { organizationId: "org-1" } });

    await wrapper.findAll('[role="group"] button')[2].trigger("click");
    await askButton(wrapper).trigger("click");
    await flushPromises();

    expect(client.query).toHaveBeenCalledTimes(1);
    expect(client.query.mock.calls[0][0].variables).toMatchObject({
      goal: "win-back",
      organizationId: "org-1",
      refresh: false,
    });
    expect(wrapper.get(".sales-rep-assistant__summary").text()).toBe("One customer stopped ordering.");
  });

  it("shows the unavailable message, never an error page, when the request fails", async () => {
    client.query.mockRejectedValue(new Error("GraphQL error"));
    const wrapper = createWrapper();

    await askButton(wrapper).trigger("click");
    await flushPromises();

    expect(wrapper.get('[data-test-id="assistant-message-label"]').text()).toBe("sales_rep.assistant.unavailable");
    expect(askButton(wrapper).text()).toBe("sales_rep.assistant.try_again");
  });
});
