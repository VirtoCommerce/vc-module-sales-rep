<template>
  <LayoutWidget :title="t('sales_rep.assistant.title')" size="md" class="sales-rep-assistant">
    <template #default-container>
      <div ref="body" class="sales-rep-assistant__body">
        <p class="sales-rep-assistant__intro">{{ t("sales_rep.assistant.intro") }}</p>

        <!-- Standalone tab switches carry no disabled state for assistive technology; the group states it for all. -->
        <div
          class="sales-rep-assistant__goals"
          role="group"
          :aria-label="t('sales_rep.assistant.goal_label')"
          :aria-disabled="isLoading || undefined"
          data-test-id="assistant-goals-section"
        >
          <SalesRepRuleChip
            v-for="option in ASSISTANT_GOALS"
            :key="option"
            :value="option"
            :model-value="goal"
            :label="t(ASSISTANT_GOAL_LABEL_KEYS[option])"
            :disabled="isLoading"
            @change="selectGoal"
          />
        </div>

        <!-- Mounted with the widget and only its text swapped: a live region that appears together with its text is
             not reliably announced. Visually hidden, so an empty one leaves no gap in the column. -->
        <p class="sales-rep-assistant__announcement" role="status" aria-live="polite" aria-atomic="true">
          {{ announcement }}
        </p>

        <p
          v-if="isLoading"
          ref="progress"
          class="sales-rep-assistant__progress"
          tabindex="-1"
          data-test-id="assistant-progress-label"
        >
          {{ t("sales_rep.assistant.loading") }}
        </p>

        <div v-else-if="message" ref="messageBox" class="sales-rep-assistant__message" tabindex="-1">
          <VcAlert :color="message.color" variant="soft" size="sm" icon>
            <span data-test-id="assistant-message-label">{{ message.text }}</span>
          </VcAlert>
        </div>

        <VcButton
          v-if="!answer"
          class="sales-rep-assistant__ask"
          prepend-icon="sparkles"
          :loading="isLoading"
          data-test-id="assistant-ask-button"
          @click="ask"
        >
          {{ askLabel }}
        </VcButton>

        <div v-if="isLoading && !answer" class="sales-rep-assistant__skeletons" aria-hidden="true">
          <div v-for="index in SKELETON_ROWS" :key="index" class="sales-rep-assistant__skeleton" />
        </div>

        <div v-if="answer" class="sales-rep-assistant__answer" data-test-id="assistant-answer-section">
          <p ref="summary" class="sales-rep-assistant__summary" tabindex="-1">{{ answer.summary }}</p>

          <section class="sales-rep-assistant__section">
            <VcTypography tag="h2" variant="h6">{{ t("sales_rep.assistant.steps_title") }}</VcTypography>

            <ol v-if="answer.recommendations.length" class="sales-rep-assistant__steps">
              <li v-for="(step, index) in answer.recommendations" :key="index" class="sales-rep-assistant__step">
                <AssistantRecommendation :recommendation="step" :show-customer="!organizationId" />
              </li>
            </ol>

            <p v-else class="sales-rep-assistant__note" data-test-id="assistant-no-steps-label">
              {{ t("sales_rep.assistant.no_steps") }}
            </p>
          </section>

          <section v-if="answer.missingData.length" class="sales-rep-assistant__section">
            <VcTypography tag="h2" variant="h6">{{ t("sales_rep.assistant.missing_title") }}</VcTypography>

            <ul class="sales-rep-assistant__missing">
              <li v-for="(item, index) in answer.missingData" :key="index">{{ item }}</li>
            </ul>
          </section>

          <div class="sales-rep-assistant__footer">
            <div class="sales-rep-assistant__meta">
              <span v-if="generatedLabel" data-test-id="assistant-generated-label">{{ generatedLabel }}</span>

              <VcButton
                class="sales-rep-assistant__refresh"
                variant="outline"
                size="sm"
                prepend-icon="refresh-cw"
                :loading="isLoading"
                data-test-id="assistant-refresh-button"
                @click="refresh"
              >
                {{ t("sales_rep.assistant.refresh") }}
              </VcButton>
            </div>

            <p class="sales-rep-assistant__disclaimer">{{ t("sales_rep.assistant.ai_notice") }}</p>
          </div>
        </div>
      </div>
    </template>
  </LayoutWidget>
</template>

<script setup lang="ts">
import { computed, nextTick, useTemplateRef, watch } from "vue";
import { useI18n } from "vue-i18n";
import { LayoutWidget } from "@vc-frontend/core";
import {
  ASSISTANT_ACTIVITY_SOURCE_NONE,
  ASSISTANT_GOAL_LABEL_KEYS,
  ASSISTANT_GOALS,
  ASSISTANT_SEARCH_GAPS_GOAL,
} from "../assistant";
import { useSalesRepAssistant } from "../composables/useSalesRepAssistant";
import AssistantRecommendation from "./assistant-recommendation.vue";
import SalesRepRuleChip from "./sales-rep-rule-chip.vue";
import type { AssistantGoalType } from "../assistant";
import type { AssistantStateType } from "../composables/useSalesRepAssistant";

interface IProps {
  /** Set on the customer profile: the answer is about that one customer. Absent on the dashboard: the whole book. */
  organizationId?: string;
}

type MessageType = { text: string; color: "info" | "warning" };

const props = defineProps<IProps>();

// One bar per line of the summary the answer opens with.
const SKELETON_ROWS = 4;

const { t, d } = useI18n();

const { goal, state, answer, activitySource, ask, refresh, setGoal } = useSalesRepAssistant(() => props.organizationId);

const body = useTemplateRef<HTMLElement>("body");
const progress = useTemplateRef<HTMLElement>("progress");
const messageBox = useTemplateRef<HTMLElement>("messageBox");
const summary = useTemplateRef<HTMLElement>("summary");

const isLoading = computed(() => state.value === "loading");

const askLabel = computed(() =>
  state.value === "unavailable" || state.value === "timed_out"
    ? t("sales_rep.assistant.try_again")
    : t("sales_rep.assistant.ask"),
);

const message = computed<MessageType | undefined>(() => {
  switch (state.value) {
    case "no_data": {
      const isActivityMissing =
        goal.value === ASSISTANT_SEARCH_GAPS_GOAL && activitySource.value === ASSISTANT_ACTIVITY_SOURCE_NONE;
      return {
        text: isActivityMissing ? t("sales_rep.assistant.no_activity") : t("sales_rep.assistant.no_data"),
        color: "info",
      };
    }
    case "limit_reached":
      return { text: t("sales_rep.assistant.limit_reached"), color: "warning" };
    case "unavailable":
      return { text: t("sales_rep.assistant.unavailable"), color: "warning" };
    case "timed_out":
      return { text: t("sales_rep.assistant.timed_out"), color: "warning" };
    default:
      return undefined;
  }
});

const announcement = computed(() => {
  if (isLoading.value) {
    return t("sales_rep.assistant.loading");
  }

  if (state.value === "ok") {
    return t("sales_rep.assistant.ready");
  }

  return message.value?.text ?? "";
});

const generatedLabel = computed(() => {
  const generatedAt = answer.value?.generatedAt as string | undefined;
  if (!generatedAt) {
    return "";
  }

  const date = d(new Date(generatedAt), {
    year: "numeric",
    month: "short",
    day: "numeric",
    hour: "numeric",
    minute: "2-digit",
  });
  return answer.value?.isCached
    ? t("sales_rep.assistant.generated_cached", { date })
    : t("sales_rep.assistant.generated", { date });
});

// The pressed button is disabled or removed by the change it starts, so focus goes where the widget's news is. Read
// before the DOM update (pre flush), while the focused element still exists; focus the rep moved elsewhere stays put.
watch(state, (next) => {
  if (next === "idle" || !body.value?.contains(document.activeElement)) {
    return;
  }

  void nextTick(() => focusTarget(next)?.focus());
});

function focusTarget(next: AssistantStateType): HTMLElement | null {
  if (next === "loading") {
    return progress.value;
  }

  return next === "ok" ? summary.value : messageBox.value;
}

function selectGoal(value: AssistantGoalType): void {
  // A standalone tab switch still emits on Enter while disabled.
  if (!isLoading.value) {
    setGoal(value);
  }
}
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.sales-rep-assistant {
  // The figures inside a step switch to two columns by the widget's width, not the viewport's.
  &__body {
    @apply flex flex-col gap-4 px-6 pb-5 pt-4;

    container-type: inline-size;
  }

  &__intro {
    @apply text-sm text-neutral-700;
  }

  &__goals {
    @apply flex flex-wrap items-center gap-1;
  }

  &__progress {
    @apply text-sm text-neutral-700;
  }

  &__announcement {
    @apply sr-only;
  }

  &__ask {
    @apply self-start;
  }

  &__skeletons {
    @apply flex flex-col gap-2;
  }

  &__skeleton {
    @apply h-4 rounded-[--vc-radius] bg-neutral-100 motion-safe:animate-pulse;

    &:last-child {
      @apply w-2/3;
    }
  }

  &__answer {
    @apply flex flex-col gap-5;
  }

  // Every text below is model-written: a long unbroken token must wrap rather than widen the widget.
  &__summary {
    @apply text-sm text-neutral-900 [overflow-wrap:anywhere];
  }

  &__section {
    @apply flex flex-col gap-3;
  }

  &__steps {
    @apply flex flex-col;
  }

  &__step {
    @apply border-b border-neutral-100 py-4 first:pt-0 last:border-b-0 last:pb-0;
  }

  &__note {
    @apply text-sm text-neutral-700;
  }

  &__missing {
    @apply flex list-disc flex-col gap-1 ps-5 text-sm text-neutral-700 [overflow-wrap:anywhere];
  }

  &__footer {
    @apply flex flex-col gap-2 border-t border-neutral-100 pt-4;
  }

  &__meta {
    @apply flex flex-wrap items-center justify-between gap-2 text-xs text-neutral-600;
  }

  &__refresh {
    @apply shrink-0;
  }

  &__disclaimer {
    @apply text-xs text-neutral-600;
  }
}
</style>
