import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { effectScope, nextTick, ref } from "vue";
import { SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT } from "@vc-frontend/core";
import { ASSISTANT_MAX_WAIT_MS, ASSISTANT_POLL_INTERVAL_MS } from "../constants";
import { useSalesRepAssistant } from "./useSalesRepAssistant";
import type { SalesRepAssistantAdviceQuery, SalesRepAssistantAdviceQueryVariables } from "../api/graphql/types";
import type { AssistantAdviceType } from "../assistant";
import type { EffectScope } from "vue";

type QueryOptionsType = {
  variables: SalesRepAssistantAdviceQueryVariables;
  fetchPolicy: string;
  context: Record<string, unknown>;
};

type ResultType = { data: SalesRepAssistantAdviceQuery };

const client = vi.hoisted(() => ({
  query: vi.fn<(options: QueryOptionsType) => Promise<ResultType>>(),
}));

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  globals: { storeId: "test-store", cultureName: "de-DE", currencyCode: "EUR" },
  graphqlClient: client,
}));

function advice(overrides: Partial<AssistantAdviceType> = {}): AssistantAdviceType {
  return {
    status: "ok",
    goal: "repeat-orders",
    generatedAt: "2026-12-01T09:30:00Z",
    isCached: false,
    activitySource: "platform",
    summary: "Two customers are past their usual gap.",
    recommendations: [],
    missingData: [],
    ...overrides,
  };
}

function answer(node: AssistantAdviceType | undefined) {
  return Promise.resolve({ data: { salesRepAssistantAdvice: node } });
}

// The shapes apollo rejects with: errors the API itself returned, the host's 60-second abort, a proxy's gateway answer,
// and a connection that never reached the server.
const graphQLError = () => Object.assign(new Error("Validation failed"), { graphQLErrors: [{ message: "x" }] });
const timeoutError = () =>
  Object.assign(new Error("signal timed out"), { graphQLErrors: [], networkError: { name: "TimeoutError" } });
const gatewayError = () =>
  Object.assign(new Error("Response not successful"), {
    graphQLErrors: [],
    networkError: { name: "ServerError", statusCode: 504 },
  });
const offlineError = () =>
  Object.assign(new Error("Failed to fetch"), { graphQLErrors: [], networkError: { name: "TypeError" } });

function deferred() {
  let resolve: (value: ResultType) => void = () => {};
  let reject: (error: unknown) => void = () => {};
  const promise = new Promise<ResultType>((done, fail) => {
    resolve = done;
    reject = fail;
  });
  return { promise, resolve, reject };
}

const sentRefreshFlags = () => client.query.mock.calls.map(([options]) => options.variables.refresh);

let scope: EffectScope;

function setup(organizationId?: string) {
  const id = ref(organizationId);
  const assistant = scope.run(() => useSalesRepAssistant(id));
  if (!assistant) {
    throw new Error("the scope did not run");
  }
  return { ...assistant, organizationId: id };
}

beforeEach(() => {
  vi.useFakeTimers();
  scope = effectScope();
  client.query.mockReset();
});

afterEach(() => {
  scope.stop();
  vi.useRealTimers();
});

describe("useSalesRepAssistant: asking", () => {
  it("sends nothing on its own, and nothing when the goal changes", async () => {
    const { setGoal, state } = setup();

    setGoal("win-back");
    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS);

    expect(client.query).not.toHaveBeenCalled();
    expect(state.value).toBe("idle");
  });

  it("asks for the chosen goal with the store, culture and currency, without the global error toast", async () => {
    client.query.mockReturnValue(answer(advice()));
    const { ask, setGoal } = setup("org-1");

    setGoal("search-gaps");
    await nextTick();
    ask();
    await vi.advanceTimersByTimeAsync(0);

    expect(client.query).toHaveBeenCalledTimes(1);
    expect(client.query.mock.calls[0][0]).toMatchObject({
      variables: {
        storeId: "test-store",
        goal: "search-gaps",
        organizationId: "org-1",
        cultureName: "de-DE",
        currencyCode: "EUR",
        refresh: false,
      },
      fetchPolicy: "no-cache",
      context: SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT,
    });
  });

  it("asks about the whole book when no customer is given", async () => {
    client.query.mockReturnValue(answer(advice()));
    const { ask } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(0);

    expect(client.query.mock.calls[0][0].variables.organizationId).toBeUndefined();
  });

  it("is loading until the answer arrives, then holds it", async () => {
    const response = deferred();
    client.query.mockReturnValue(response.promise);
    const { ask, state, answer: current } = setup();

    ask();

    expect(state.value).toBe("loading");

    response.resolve({ data: { salesRepAssistantAdvice: advice({ summary: "Ready." }) } });
    await vi.advanceTimersByTimeAsync(0);

    expect(state.value).toBe("ok");
    expect(current.value?.summary).toBe("Ready.");
  });

  it.each([
    ["no_data", "no_data"],
    ["limit_reached", "limit_reached"],
    ["unavailable", "unavailable"],
    ["a status this plugin does not know", "unavailable"],
    // A status is a server string: it must not resolve through the lookup table's prototype.
    ["constructor", "unavailable"],
  ])("settles a %s answer as %s, with no answer to show", async (status, expected) => {
    client.query.mockReturnValue(answer(advice({ status, summary: undefined, activitySource: "none" })));
    const { ask, state, answer: current, activitySource } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(0);

    expect(state.value).toBe(expected);
    expect(current.value).toBeUndefined();
    expect(activitySource.value).toBe("none");
  });

  // The rep does not serve this customer: the server answers null, never an error.
  it("treats a null answer as unavailable and holds no advice", async () => {
    client.query.mockReturnValue(answer(undefined));
    const { ask, state, answer: current } = setup("someone-elses-org");

    ask();
    await vi.advanceTimersByTimeAsync(0);

    expect(state.value).toBe("unavailable");
    expect(current.value).toBeUndefined();
  });

  it.each([
    ["an error the API returned", graphQLError],
    ["a connection that never reached the server", offlineError],
  ])("ends a first request that fails with %s as unavailable, without polling", async (_case, error) => {
    client.query.mockRejectedValue(error());
    const { ask, state } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS);

    expect(state.value).toBe("unavailable");
    expect(client.query).toHaveBeenCalledTimes(1);
  });

  it("asks again after a failure when the rep tries again", async () => {
    client.query.mockRejectedValueOnce(graphQLError()).mockReturnValue(answer(advice()));
    const { ask, state } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(0);
    ask();
    await vi.advanceTimersByTimeAsync(0);

    expect(client.query).toHaveBeenCalledTimes(2);
    expect(state.value).toBe("ok");
  });

  // The run guard covers the failure path too: an old run's late rejection must not overwrite a newer state.
  it("ignores a late failure of a run the rep has already left", async () => {
    const first = deferred();
    client.query.mockReturnValueOnce(first.promise).mockReturnValue(answer(advice({ summary: "For win-back." })));
    const { ask, setGoal, state, answer: current } = setup();

    ask();
    setGoal("win-back");
    await nextTick();
    ask();
    await vi.advanceTimersByTimeAsync(0);
    first.reject(graphQLError());
    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS);

    expect(state.value).toBe("ok");
    expect(current.value?.summary).toBe("For win-back.");
    expect(client.query).toHaveBeenCalledTimes(2);
  });
});

describe("useSalesRepAssistant: waiting for an answer that is not ready", () => {
  it("asks again without refresh every few seconds until the answer is ready", async () => {
    client.query
      .mockReturnValueOnce(answer(advice({ status: "pending" })))
      .mockReturnValueOnce(answer(advice({ status: "pending" })))
      .mockReturnValue(answer(advice()));
    const { ask, state } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(0);

    expect(state.value).toBe("loading");
    expect(client.query).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS);

    expect(client.query).toHaveBeenCalledTimes(2);

    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS);

    expect(client.query).toHaveBeenCalledTimes(3);
    expect(state.value).toBe("ok");
    expect(sentRefreshFlags()).toEqual([false, false, false]);

    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS);

    expect(client.query).toHaveBeenCalledTimes(3);
  });

  it("gives up after about three minutes and says the answer is taking longer than usual", async () => {
    client.query.mockReturnValue(answer(advice({ status: "pending" })));
    const { ask, state } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS + ASSISTANT_POLL_INTERVAL_MS);

    expect(state.value).toBe("timed_out");
    const calls = client.query.mock.calls.length;
    expect(calls).toBe(ASSISTANT_MAX_WAIT_MS / ASSISTANT_POLL_INTERVAL_MS + 1);

    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS);

    expect(client.query).toHaveBeenCalledTimes(calls);
  });

  // The generation keeps running on the server; one dropped read in the middle of the wait must not end the run.
  it("keeps polling when a poll fails once, and shows the answer that follows", async () => {
    client.query
      .mockReturnValueOnce(answer(advice({ status: "pending" })))
      .mockRejectedValueOnce(offlineError())
      .mockReturnValue(answer(advice({ summary: "After the hiccup." })));
    const { ask, state, answer: current } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS);

    expect(client.query).toHaveBeenCalledTimes(2);
    expect(state.value).toBe("loading");

    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS);

    expect(state.value).toBe("ok");
    expect(current.value?.summary).toBe("After the hiccup.");
    expect(sentRefreshFlags()).toEqual([false, false, false]);
  });

  it("treats even an API error on a poll as not ready yet", async () => {
    client.query
      .mockReturnValueOnce(answer(advice({ status: "pending" })))
      .mockRejectedValueOnce(graphQLError())
      .mockReturnValue(answer(advice()));
    const { ask, state } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS * 2);

    expect(state.value).toBe("ok");
  });

  it.each([
    ["the host's 60-second abort", timeoutError],
    ["a proxy's gateway timeout", gatewayError],
  ])("keeps polling when the first request is cut by %s", async (_case, error) => {
    client.query.mockRejectedValueOnce(error()).mockReturnValue(answer(advice()));
    const { ask, state } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(0);

    expect(state.value).toBe("loading");

    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS);

    expect(state.value).toBe("ok");
    expect(sentRefreshFlags()).toEqual([false, false]);
  });

  it("gives up at the deadline when every poll keeps failing", async () => {
    client.query.mockRejectedValueOnce(timeoutError()).mockRejectedValue(offlineError());
    const { ask, state } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS + ASSISTANT_POLL_INTERVAL_MS);

    expect(state.value).toBe("timed_out");
  });

  it("stops polling when the goal changes, and drops the answer that was in flight", async () => {
    const late = deferred();
    client.query.mockReturnValueOnce(answer(advice({ status: "pending" }))).mockReturnValueOnce(late.promise);
    const { ask, setGoal, state, answer: current } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS);
    expect(client.query).toHaveBeenCalledTimes(2);

    setGoal("win-back");
    await nextTick();
    late.resolve({ data: { salesRepAssistantAdvice: advice({ summary: "For the old goal." }) } });
    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS);

    expect(client.query).toHaveBeenCalledTimes(2);
    expect(state.value).toBe("idle");
    expect(current.value).toBeUndefined();
  });

  it("stops polling when the profile moves to another customer", async () => {
    client.query.mockReturnValue(answer(advice({ status: "pending" })));
    const { ask, organizationId, state } = setup("org-1");

    ask();
    await vi.advanceTimersByTimeAsync(0);
    organizationId.value = "org-2";
    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS);

    expect(client.query).toHaveBeenCalledTimes(1);
    expect(state.value).toBe("idle");
  });

  it("stops polling when the widget goes away", async () => {
    client.query.mockReturnValue(answer(advice({ status: "pending" })));
    const { ask } = setup();

    ask();
    await vi.advanceTimersByTimeAsync(0);
    scope.stop();
    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS);

    expect(client.query).toHaveBeenCalledTimes(1);
  });
});

describe("useSalesRepAssistant: refresh", () => {
  async function withAnswer() {
    client.query.mockReturnValueOnce(answer(advice({ summary: "Earlier answer.", isCached: true })));
    const assistant = setup();
    assistant.ask();
    await vi.advanceTimersByTimeAsync(0);
    return assistant;
  }

  // `refresh: true` starts a new paid generation; the polls must only join it.
  it("sends refresh exactly once, then polls without it", async () => {
    const { refresh, state, answer: current } = await withAnswer();
    client.query
      .mockReturnValueOnce(answer(advice({ status: "pending" })))
      .mockReturnValueOnce(answer(advice({ status: "pending" })))
      .mockReturnValue(answer(advice({ summary: "Fresh." })));

    refresh();
    await vi.advanceTimersByTimeAsync(ASSISTANT_POLL_INTERVAL_MS * 3);

    expect(sentRefreshFlags()).toEqual([false, true, false, false]);
    expect(state.value).toBe("ok");
    expect(current.value?.summary).toBe("Fresh.");
  });

  it("keeps the previous answer while the fresh one is produced", async () => {
    const { refresh, state, answer: current } = await withAnswer();
    client.query.mockReturnValue(new Promise(() => {}));

    refresh();

    expect(state.value).toBe("loading");
    expect(current.value?.summary).toBe("Earlier answer.");
  });

  it.each([
    ["limit_reached", () => answer(advice({ status: "limit_reached", summary: undefined }))],
    ["unavailable", () => answer(advice({ status: "unavailable", summary: undefined }))],
    ["unavailable", () => Promise.reject(graphQLError())],
    ["unavailable", () => answer(undefined)],
    ["no_data", () => answer(advice({ status: "no_data", summary: undefined }))],
  ])("keeps the previous answer when a refresh ends as %s", async (expected, response) => {
    const { refresh, state, answer: current } = await withAnswer();
    client.query.mockImplementation(response);

    refresh();
    await vi.advanceTimersByTimeAsync(0);

    expect(state.value).toBe(expected);
    expect(current.value?.summary).toBe("Earlier answer.");
  });

  it("keeps the previous answer when a refresh runs past the deadline", async () => {
    const { refresh, state, answer: current } = await withAnswer();
    client.query.mockReturnValue(answer(advice({ status: "pending" })));

    refresh();
    await vi.advanceTimersByTimeAsync(ASSISTANT_MAX_WAIT_MS + ASSISTANT_POLL_INTERVAL_MS);

    expect(state.value).toBe("timed_out");
    expect(current.value?.summary).toBe("Earlier answer.");
  });

  it("drops the previous answer when the rep asks anew", async () => {
    const { ask, answer: current } = await withAnswer();
    client.query.mockReturnValue(new Promise(() => {}));

    ask();

    expect(current.value).toBeUndefined();
  });
});
