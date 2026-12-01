import { computed, onScopeDispose, readonly, ref, shallowRef, toValue, watch } from "vue";
import { globals, graphqlClient, Logger, SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT } from "@vc-frontend/core";
import { SalesRepAssistantAdviceDocument } from "../api/graphql/types";
import { ASSISTANT_GOALS, ASSISTANT_STATUS } from "../assistant";
import { ASSISTANT_MAX_WAIT_MS, ASSISTANT_POLL_INTERVAL_MS } from "../constants";
import type { AssistantAdviceType, AssistantGoalType } from "../assistant";
import type { MaybeRefOrGetter } from "vue";

export type AssistantStateType = "idle" | "loading" | "ok" | "no_data" | "limit_reached" | "unavailable" | "timed_out";

const SETTLED_STATES: Record<string, AssistantStateType> = {
  [ASSISTANT_STATUS.ok]: "ok",
  [ASSISTANT_STATUS.noData]: "no_data",
  [ASSISTANT_STATUS.limitReached]: "limit_reached",
  [ASSISTANT_STATUS.unavailable]: "unavailable",
};

// What a proxy answers when it cuts a long request; the generation behind it keeps running on the server.
const GATEWAY_STATUS_CODES = new Set([502, 503, 504]);

type FailureType = { graphQLErrors?: unknown[]; networkError?: { name?: string; statusCode?: number } | null };

function settledState(node: AssistantAdviceType | undefined): AssistantStateType {
  // null: the rep does not serve this customer, which the widget treats like any other unavailable answer.
  return node && Object.hasOwn(SETTLED_STATES, node.status) ? SETTLED_STATES[node.status] : "unavailable";
}

// The host aborts every request at 60 seconds, and a proxy may cut it sooner; neither stops the generation.
function isCutConnection(error: unknown): boolean {
  const { graphQLErrors, networkError } = (error ?? {}) as FailureType;
  if (graphQLErrors?.length || !networkError) {
    return false;
  }

  return networkError.name === "TimeoutError" || GATEWAY_STATUS_CODES.has(networkError.statusCode ?? 0);
}

/**
 * Every answer is a paid model call, so nothing here runs on its own: the rep asks, and the composable asks again only
 * while the answer is not ready. An imperative read rather than `useSalesRepHubQuery`, whose reactive variables would
 * refetch on their own, and a `refresh: true` left in them would start another paid call.
 */
export function useSalesRepAssistant(organizationId: MaybeRefOrGetter<string | undefined>) {
  const goal = ref<AssistantGoalType>(ASSISTANT_GOALS[0]);
  const state = ref<AssistantStateType>("idle");
  // The last `ok` answer for this goal and customer: a refresh that fails or is refused leaves it on screen.
  const answer = shallowRef<AssistantAdviceType>();
  const latest = shallowRef<AssistantAdviceType>();

  // Bumped by every request and every reset, so a late response or a queued poll of an older run is dropped.
  let run = 0;
  let pollTimer: ReturnType<typeof setTimeout> | undefined;

  function stop(): void {
    run += 1;
    clearTimeout(pollTimer);
    pollTimer = undefined;
  }

  function settle(node: AssistantAdviceType | undefined): void {
    latest.value = node;
    if (node?.status === ASSISTANT_STATUS.ok) {
      answer.value = node;
    }
    state.value = settledState(node);
  }

  function pollOrGiveUp(currentRun: number, startedAt: number): void {
    if (Date.now() - startedAt >= ASSISTANT_MAX_WAIT_MS) {
      state.value = "timed_out";
      return;
    }

    pollTimer = setTimeout(() => void fetchAdvice(false, currentRun, startedAt, true), ASSISTANT_POLL_INTERVAL_MS);
  }

  async function fetchAdvice(refresh: boolean, currentRun: number, startedAt: number, isPoll = false): Promise<void> {
    let node: AssistantAdviceType | undefined;

    try {
      const { data } = await graphqlClient.query({
        query: SalesRepAssistantAdviceDocument,
        variables: {
          storeId: globals.storeId,
          goal: goal.value,
          organizationId: toValue(organizationId),
          cultureName: globals.cultureName,
          currencyCode: globals.currencyCode,
          refresh,
        },
        fetchPolicy: "no-cache",
        context: SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT,
      });
      node = data?.salesRepAssistantAdvice ?? undefined;
    } catch (error) {
      if (currentRun !== run) {
        return;
      }

      Logger.error("[sales-rep] salesRepAssistantAdvice failed:", error);
      // Once the server may be generating, a failed read means "not ready yet", not "unavailable".
      if (isPoll || isCutConnection(error)) {
        pollOrGiveUp(currentRun, startedAt);
      } else {
        settle(undefined);
      }
      return;
    }

    if (currentRun !== run) {
      return;
    }

    if (node?.status === ASSISTANT_STATUS.pending) {
      pollOrGiveUp(currentRun, startedAt);
    } else {
      settle(node);
    }
  }

  function request(refresh: boolean): void {
    stop();
    if (!refresh) {
      answer.value = undefined;
    }
    state.value = "loading";
    void fetchAdvice(refresh, run, Date.now());
  }

  function reset(): void {
    stop();
    answer.value = undefined;
    latest.value = undefined;
    state.value = "idle";
  }

  function ask(): void {
    request(false);
  }

  function refresh(): void {
    request(true);
  }

  function setGoal(value: AssistantGoalType): void {
    goal.value = value;
  }

  // An answer belongs to one goal and one customer. vue-router keeps a page's instance on a param change; no link moves
  // the profile from one customer to another today, and the reset keeps an answer from outliving its customer if one does.
  watch(goal, reset);
  watch(() => toValue(organizationId), reset);
  onScopeDispose(stop);

  return {
    goal: readonly(goal),
    state: readonly(state),
    answer: computed(() => answer.value),
    activitySource: computed(() => latest.value?.activitySource),
    ask,
    refresh,
    setGoal,
  };
}
