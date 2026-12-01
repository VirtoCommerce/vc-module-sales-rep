import { mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { nextTick } from "vue";
import { VcButton, VcTabSwitch } from "@vc-frontend/core";
import { createWrapperFactory } from "@vc-frontend/core/testing";
import { CUSTOMER_PROFILE_ROUTE_NAME } from "../constants";
import SalesRepAssistant from "./sales-rep-assistant.vue";
import type { AssistantAdviceType, AssistantGoalType, AssistantRecommendationType } from "../assistant";
import type { AssistantStateType } from "../composables/useSalesRepAssistant";

const assistant = await vi.hoisted(async () => {
  const { ref } = await import("vue");
  return {
    goal: ref<AssistantGoalType>("repeat-orders"),
    state: ref<AssistantStateType>("idle"),
    answer: ref<AssistantAdviceType | undefined>(undefined),
    activitySource: ref<string | undefined>(undefined),
    ask: vi.fn(),
    refresh: vi.fn(),
    setGoal: vi.fn(),
  };
});

vi.mock("../composables/useSalesRepAssistant", () => ({ useSalesRepAssistant: () => assistant }));

function step(overrides: Partial<AssistantRecommendationType> = {}): AssistantRecommendationType {
  return {
    title: "Ask whether an order is due",
    action: "Call to ask whether an order is due.",
    reason: "No order in 64 days against a median gap of 22.",
    confidence: "medium",
    organizationId: "org-1",
    organizationName: "Acme Hardware",
    evidence: [
      { metric: "last_order", value: "64 days" },
      { metric: "order_gap", value: "median 22 days, longest 24 days", period: "24 months" },
    ],
    ...overrides,
  };
}

function okAdvice(overrides: Partial<AssistantAdviceType> = {}): AssistantAdviceType {
  return {
    status: "ok",
    goal: "repeat-orders",
    generatedAt: "2026-12-01T09:30:00Z",
    isCached: false,
    activitySource: "platform",
    summary: "Two of your six customers are past their usual gap.",
    recommendations: [step(), step({ title: "Check in on a slightly late reorder", organizationId: "org-4" })],
    missingData: ["Orders customers placed themselves online."],
    ...overrides,
  };
}

// Slot-rendering stubs: the texts under test live in these components' slots.
const VcLinkStub = { name: "VcLinkStub", props: ["to"], template: "<a><slot /></a>" };
const VcAlertStub = { name: "VcAlertStub", props: ["color"], template: '<div class="vc-alert"><slot /></div>' };
const VcBadgeStub = { name: "VcBadgeStub", template: '<span class="vc-badge"><slot /></span>' };
const MetricHintStub = { name: "MetricHint", props: ["entry", "label"], template: "<span />" };
// Renders the tag it is given, as the real one does, so heading levels can be read.
const VcTypographyStub = { props: ["tag"], template: '<component :is="tag"><slot /></component>' };

// The tab switch and the button stay the facade's markup mirrors: the tests click the chips and read the button state.
const createWrapper = createWrapperFactory(mount, SalesRepAssistant, {
  global: {
    components: { VcTabSwitch, VcButton },
    stubs: {
      VcAlert: VcAlertStub,
      VcBadge: VcBadgeStub,
      VcIcon: true,
      VcTooltip: true,
      VcLink: VcLinkStub,
      MetricHint: MetricHintStub,
      VcTypography: VcTypographyStub,
    },
  },
});

type WrapperType = ReturnType<typeof createWrapper>;

const goalGroup = (wrapper: WrapperType) => wrapper.get('[role="group"]');
const chips = (wrapper: WrapperType) => goalGroup(wrapper).findAll("button");
const askButton = (wrapper: WrapperType) => wrapper.find('[data-test-id="assistant-ask-button"]');
const liveRegion = (wrapper: WrapperType) => wrapper.get('[role="status"]');
const message = (wrapper: WrapperType) => wrapper.find('[data-test-id="assistant-message-label"]');
const answer = (wrapper: WrapperType) => wrapper.find('[data-test-id="assistant-answer-section"]');
const steps = (wrapper: WrapperType) => wrapper.findAll(".assistant-recommendation");
const refreshButton = (wrapper: WrapperType) => wrapper.find('[data-test-id="assistant-refresh-button"]');
const progress = (wrapper: WrapperType) => wrapper.find('[data-test-id="assistant-progress-label"]');

beforeEach(() => {
  assistant.goal.value = "repeat-orders";
  assistant.state.value = "idle";
  assistant.answer.value = undefined;
  assistant.activitySource.value = undefined;
  assistant.ask.mockClear();
  assistant.refresh.mockClear();
  assistant.setGoal.mockClear();
});

describe("SalesRepAssistant before asking", () => {
  it("explains itself and offers the four goals and the ask button", () => {
    const wrapper = createWrapper();

    expect(wrapper.text()).toContain("sales_rep.assistant.intro");
    expect(goalGroup(wrapper).attributes("aria-label")).toBe("sales_rep.assistant.goal_label");
    expect(chips(wrapper).map((chip) => chip.text())).toEqual([
      "sales_rep.assistant.goals.repeat_orders",
      "sales_rep.assistant.goals.average_order_value",
      "sales_rep.assistant.goals.win_back",
      "sales_rep.assistant.goals.search_gaps",
    ]);
    expect(chips(wrapper).map((chip) => chip.attributes("aria-pressed"))).toEqual(["true", "false", "false", "false"]);
    expect(askButton(wrapper).text()).toBe("sales_rep.assistant.ask");
    expect(answer(wrapper).exists()).toBe(false);
    expect(liveRegion(wrapper).text()).toBe("");
  });

  it("changes the goal on a chip, and asks only on the button", async () => {
    const wrapper = createWrapper();

    await chips(wrapper)[2].trigger("click");

    expect(assistant.setGoal).toHaveBeenCalledWith("win-back");
    expect(assistant.ask).not.toHaveBeenCalled();

    await askButton(wrapper).trigger("click");

    expect(assistant.ask).toHaveBeenCalledTimes(1);
  });
});

describe("SalesRepAssistant while the answer is produced", () => {
  beforeEach(() => {
    assistant.state.value = "loading";
  });

  it("says how long it usually takes, in the live region too", () => {
    const wrapper = createWrapper();

    expect(progress(wrapper).text()).toBe("sales_rep.assistant.loading");
    expect(liveRegion(wrapper).text()).toBe("sales_rep.assistant.loading");
    expect(liveRegion(wrapper).attributes()).toMatchObject({ "aria-live": "polite", "aria-atomic": "true" });
    expect(wrapper.findAll(".sales-rep-assistant__skeleton").length).toBeGreaterThan(0);
  });

  it("keeps the button busy and tells assistive technology the goals are locked", async () => {
    const wrapper = createWrapper();

    expect(askButton(wrapper).attributes()).toMatchObject({ disabled: "", "aria-busy": "true" });
    expect(goalGroup(wrapper).attributes("aria-disabled")).toBe("true");
    // The facade types the switch as a generic component, so its props are read untyped.
    expect(
      wrapper.findAllComponents(VcTabSwitch).map((chip) => (chip.props() as { disabled?: boolean }).disabled),
    ).toEqual([true, true, true, true]);

    // A standalone tab switch still emits on Enter while disabled.
    await chips(wrapper)[1].trigger("click");

    expect(assistant.setGoal).not.toHaveBeenCalled();
  });

  it("leaves the goals unlocked once the answer is in", () => {
    assistant.state.value = "ok";
    assistant.answer.value = okAdvice();

    expect(goalGroup(createWrapper()).attributes("aria-disabled")).toBeUndefined();
  });
});

describe("SalesRepAssistant with an answer", () => {
  beforeEach(() => {
    assistant.state.value = "ok";
    assistant.answer.value = okAdvice();
  });

  it("heads its sections one level below the page heading, and each step one below that", () => {
    const wrapper = createWrapper();

    expect(wrapper.findAll("h2").map((heading) => heading.text())).toEqual([
      "sales_rep.assistant.steps_title",
      "sales_rep.assistant.missing_title",
    ]);
    expect(wrapper.findAll("h3").map((heading) => heading.text())).toEqual([
      "Ask whether an order is due",
      "Check in on a slightly late reorder",
    ]);
  });

  it("shows the summary, then the steps in order, then what the assistant lacked", () => {
    const wrapper = createWrapper();
    const text = answer(wrapper).text();

    expect(wrapper.get(".sales-rep-assistant__summary").text()).toBe(
      "Two of your six customers are past their usual gap.",
    );
    expect(steps(wrapper).map((item) => item.get(".assistant-recommendation__title").text())).toEqual([
      "Ask whether an order is due",
      "Check in on a slightly late reorder",
    ]);
    expect(text.indexOf("sales_rep.assistant.steps_title")).toBeLessThan(
      text.indexOf("sales_rep.assistant.missing_title"),
    );
    expect(wrapper.get(".sales-rep-assistant__missing").text()).toBe("Orders customers placed themselves online.");
    expect(liveRegion(wrapper).text()).toBe("sales_rep.assistant.ready");
    expect(askButton(wrapper).exists()).toBe(false);
  });

  it("shows each step's action, reason and confidence in words", () => {
    const first = steps(createWrapper())[0];

    expect(first.get(".assistant-recommendation__action").text()).toBe("Call to ask whether an order is due.");
    expect(first.get(".assistant-recommendation__reason").text()).toBe(
      "sales_rep.assistant.reason_label No order in 64 days against a median gap of 22.",
    );
    expect(first.get(".vc-badge").text()).toBe("sales_rep.assistant.confidence.medium");
  });

  it("leaves out a confidence it has no words for", () => {
    assistant.answer.value = okAdvice({ recommendations: [step({ confidence: "certain" })] });

    expect(createWrapper().find(".vc-badge").exists()).toBe(false);
  });

  it("labels each figure, with the dictionary hint where an entry explains it", () => {
    const figures = steps(createWrapper())[0].findAll(".assistant-evidence");

    expect(figures.map((figure) => figure.find(".assistant-evidence__label").text())).toEqual([
      "sales_rep.assistant.figures.last_order",
      "sales_rep.assistant.figures.order_gap",
    ]);
    expect(figures.map((figure) => figure.get(".assistant-evidence__value").text())).toEqual([
      "64 days",
      "median 22 days, longest 24 days",
    ]);
    expect(figures[0].find(".assistant-evidence__period").exists()).toBe(false);
    expect(figures[1].get(".assistant-evidence__period").text()).toBe("24 months");

    const hint = figures[0].findComponent(MetricHintStub);
    expect(hint.props()).toEqual({ entry: "customers_last_order", label: "sales_rep.assistant.figures.last_order" });
    expect(figures[1].findComponent(MetricHintStub).exists()).toBe(false);
  });

  it("shows a figure it does not know with its value and no label", () => {
    assistant.answer.value = okAdvice({
      recommendations: [step({ evidence: [{ metric: "basket_depth", value: "7 lines", period: "90 days" }] })],
    });

    const figure = createWrapper().get(".assistant-evidence");

    expect(figure.find(".assistant-evidence__label").exists()).toBe(false);
    expect(figure.get(".assistant-evidence__value").text()).toBe("7 lines");
    expect(figure.findComponent(MetricHintStub).exists()).toBe(false);
  });

  it("links each step's customer to their profile on the dashboard", () => {
    const links = createWrapper().findAll('[data-test-id="assistant-customer-link"]');

    expect(links.map((link) => link.text())).toEqual(["Acme Hardware", "Acme Hardware"]);
    expect(links[1].findComponent(VcLinkStub).props("to")).toEqual({
      name: CUSTOMER_PROFILE_ROUTE_NAME,
      params: { organizationId: "org-4" },
    });
  });

  it("names a customer without an id as plain text", () => {
    assistant.answer.value = okAdvice({ recommendations: [step({ organizationId: undefined })] });

    const wrapper = createWrapper();

    expect(wrapper.find('[data-test-id="assistant-customer-link"]').exists()).toBe(false);
    expect(wrapper.get(".assistant-recommendation__customer").text()).toBe("Acme Hardware");
  });

  // The profile is that customer's own page.
  it("does not name the customer on their profile", () => {
    const wrapper = createWrapper({ props: { organizationId: "org-1" } });

    expect(wrapper.find(".assistant-recommendation__customer").exists()).toBe(false);
  });

  it("dates the answer, says when it is a saved one, and offers a refresh", async () => {
    const wrapper = createWrapper();

    expect(wrapper.get('[data-test-id="assistant-generated-label"]').text()).toBe("sales_rep.assistant.generated");
    expect(wrapper.text()).toContain("sales_rep.assistant.ai_notice");

    await wrapper.get('[data-test-id="assistant-refresh-button"]').trigger("click");

    expect(assistant.refresh).toHaveBeenCalledTimes(1);

    assistant.answer.value = okAdvice({ isCached: true });
    await wrapper.vm.$nextTick();

    expect(wrapper.get('[data-test-id="assistant-generated-label"]').text()).toBe(
      "sales_rep.assistant.generated_cached",
    );
  });

  it("reads zero steps as a normal answer", () => {
    assistant.answer.value = okAdvice({ recommendations: [], missingData: [] });

    const wrapper = createWrapper();

    expect(wrapper.get(".sales-rep-assistant__summary").text()).toBe(
      "Two of your six customers are past their usual gap.",
    );
    expect(wrapper.get('[data-test-id="assistant-no-steps-label"]').text()).toBe("sales_rep.assistant.no_steps");
    expect(wrapper.text()).not.toContain("sales_rep.assistant.missing_title");
  });

  // Every server string is model-written: it must reach the page as text, never as markup.
  it("shows markup in the model's text as text", () => {
    const markup = '<img src="x" onerror="alert(1)"><a href="javascript:alert(2)">click</a>';
    assistant.answer.value = okAdvice({
      summary: markup,
      recommendations: [
        step({
          title: markup,
          action: markup,
          reason: markup,
          organizationName: markup,
          evidence: [{ metric: "visits", value: markup, period: markup }],
        }),
      ],
      missingData: [markup],
    });

    const wrapper = createWrapper();

    expect(wrapper.find("img").exists()).toBe(false);
    expect(wrapper.find('a[href^="javascript"]').exists()).toBe(false);
    expect(wrapper.get(".sales-rep-assistant__summary").text()).toBe(markup);
    expect(wrapper.get(".assistant-evidence__value").text()).toBe(markup);
  });
});

describe("SalesRepAssistant without an answer", () => {
  it.each<[AssistantStateType, string, string]>([
    ["no_data", "sales_rep.assistant.no_data", "sales_rep.assistant.ask"],
    ["limit_reached", "sales_rep.assistant.limit_reached", "sales_rep.assistant.ask"],
    ["unavailable", "sales_rep.assistant.unavailable", "sales_rep.assistant.try_again"],
    ["timed_out", "sales_rep.assistant.timed_out", "sales_rep.assistant.try_again"],
  ])("says %s inline and in the live region, with a way to ask again", async (state, text, button) => {
    assistant.state.value = state;

    const wrapper = createWrapper();

    expect(message(wrapper).text()).toBe(text);
    expect(liveRegion(wrapper).text()).toBe(text);
    expect(answer(wrapper).exists()).toBe(false);
    expect(askButton(wrapper).text()).toBe(button);

    await askButton(wrapper).trigger("click");

    expect(assistant.ask).toHaveBeenCalledTimes(1);
  });

  it("says site activity is not collected when search gaps has nothing to read", () => {
    assistant.goal.value = "search-gaps";
    assistant.state.value = "no_data";
    assistant.activitySource.value = "none";

    expect(message(createWrapper()).text()).toBe("sales_rep.assistant.no_activity");
  });

  it("does not blame site activity for another goal", () => {
    assistant.goal.value = "win-back";
    assistant.state.value = "no_data";
    assistant.activitySource.value = "none";

    expect(message(createWrapper()).text()).toBe("sales_rep.assistant.no_data");
  });
});

describe("SalesRepAssistant refreshing an answer", () => {
  beforeEach(() => {
    assistant.answer.value = okAdvice();
  });

  it("keeps the answer on screen while the fresh one is produced", () => {
    assistant.state.value = "loading";

    const wrapper = createWrapper();

    expect(wrapper.get(".sales-rep-assistant__summary").text()).toBe(
      "Two of your six customers are past their usual gap.",
    );
    expect(progress(wrapper).exists()).toBe(true);
    expect(refreshButton(wrapper).attributes()).toMatchObject({ disabled: "", "aria-busy": "true" });
    expect(askButton(wrapper).exists()).toBe(false);
    expect(wrapper.find(".sales-rep-assistant__skeleton").exists()).toBe(false);
  });

  it.each<[AssistantStateType, string]>([
    ["limit_reached", "sales_rep.assistant.limit_reached"],
    ["unavailable", "sales_rep.assistant.unavailable"],
    ["timed_out", "sales_rep.assistant.timed_out"],
  ])("keeps the answer after a refresh that ends as %s, with the message above it", (state, text) => {
    assistant.state.value = state;

    const wrapper = createWrapper();
    const html = wrapper.html();

    expect(message(wrapper).text()).toBe(text);
    expect(liveRegion(wrapper).text()).toBe(text);
    expect(answer(wrapper).exists()).toBe(true);
    expect(html.indexOf("assistant-message-label")).toBeLessThan(html.indexOf("assistant-answer-section"));
    expect(refreshButton(wrapper).exists()).toBe(true);
    expect(askButton(wrapper).exists()).toBe(false);
  });
});

// Every press disables or removes the pressed button, so the widget moves focus to its news instead of losing it.
describe("SalesRepAssistant focus", () => {
  let host: HTMLElement;

  beforeEach(() => {
    host = document.createElement("div");
    document.body.append(host);
  });

  afterEach(() => {
    host.remove();
  });

  async function settle(state: AssistantStateType): Promise<void> {
    assistant.state.value = state;
    await nextTick();
    await nextTick();
  }

  it("moves from the ask button to the progress line, then to the answer's summary", async () => {
    const wrapper = createWrapper({ attachTo: host });
    (askButton(wrapper).element as HTMLElement).focus();

    await settle("loading");

    expect(document.activeElement).toBe(progress(wrapper).element);

    assistant.answer.value = okAdvice();
    await settle("ok");

    expect(document.activeElement).toBe(wrapper.get(".sales-rep-assistant__summary").element);
    wrapper.unmount();
  });

  it.each<AssistantStateType>(["no_data", "limit_reached", "unavailable", "timed_out"])(
    "moves to the message when the answer settles as %s",
    async (state) => {
      const wrapper = createWrapper({ attachTo: host });
      (askButton(wrapper).element as HTMLElement).focus();

      await settle("loading");
      await settle(state);

      expect(document.activeElement).toBe(wrapper.get(".sales-rep-assistant__message").element);
      wrapper.unmount();
    },
  );

  it("moves from the refresh button to the progress line, then to the message above the kept answer", async () => {
    assistant.state.value = "ok";
    assistant.answer.value = okAdvice();
    const wrapper = createWrapper({ attachTo: host });
    (refreshButton(wrapper).element as HTMLElement).focus();

    await settle("loading");

    expect(document.activeElement).toBe(progress(wrapper).element);

    await settle("unavailable");

    expect(document.activeElement).toBe(wrapper.get(".sales-rep-assistant__message").element);
    wrapper.unmount();
  });

  it("leaves focus alone when the rep has moved it elsewhere during the wait", async () => {
    const outside = document.createElement("button");
    document.body.append(outside);
    assistant.state.value = "loading";
    const wrapper = createWrapper({ attachTo: host });
    outside.focus();

    assistant.answer.value = okAdvice();
    await settle("ok");

    expect(document.activeElement).toBe(outside);
    wrapper.unmount();
    outside.remove();
  });
});
