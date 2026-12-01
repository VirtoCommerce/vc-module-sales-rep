<template>
  <article class="assistant-recommendation">
    <div class="assistant-recommendation__header">
      <VcTypography tag="h3" variant="base" font-weight="700" class="assistant-recommendation__title">
        {{ recommendation.title }}
      </VcTypography>

      <VcBadge
        v-if="confidenceLabelKey"
        class="assistant-recommendation__confidence"
        variant="tonal"
        size="sm"
        color="neutral"
        rounded
      >
        {{ t(confidenceLabelKey) }}
      </VcBadge>
    </div>

    <p v-if="customerName" class="assistant-recommendation__customer">
      <VcIcon class="assistant-recommendation__customer-icon" name="users" :size="14" />

      <VcLink
        v-if="customerRoute"
        :to="customerRoute"
        class="assistant-recommendation__customer-link"
        data-test-id="assistant-customer-link"
      >
        {{ customerName }}
      </VcLink>

      <span v-else>{{ customerName }}</span>
    </p>

    <p class="assistant-recommendation__action">{{ recommendation.action }}</p>

    <p class="assistant-recommendation__reason">
      <span class="assistant-recommendation__reason-label">{{ t("sales_rep.assistant.reason_label") }}</span>
      {{ recommendation.reason }}
    </p>

    <ul
      v-if="recommendation.evidence.length"
      class="assistant-recommendation__evidence"
      :aria-label="t('sales_rep.assistant.evidence_label')"
    >
      <AssistantEvidence v-for="(item, index) in recommendation.evidence" :key="index" :evidence="item" />
    </ul>
  </article>
</template>

<script setup lang="ts">
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { assistantConfidenceLabelKey } from "../assistant";
import { CUSTOMER_PROFILE_ROUTE_NAME } from "../constants";
import AssistantEvidence from "./assistant-evidence.vue";
import type { AssistantRecommendationType } from "../assistant";

interface IProps {
  recommendation: AssistantRecommendationType;
  /** On the dashboard a step names the customer it is about; on that customer's profile it would repeat the page. */
  showCustomer?: boolean;
}

const props = defineProps<IProps>();

const { t } = useI18n();

const confidenceLabelKey = computed(() => assistantConfidenceLabelKey(props.recommendation.confidence));

// The name and id come from the server's own customer list, not from the model, so the link is safe to build.
const customerName = computed(() => (props.showCustomer ? (props.recommendation.organizationName ?? "") : ""));
const customerRoute = computed(() => {
  const organizationId = props.recommendation.organizationId;
  return organizationId ? { name: CUSTOMER_PROFILE_ROUTE_NAME, params: { organizationId } } : undefined;
});
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.assistant-recommendation {
  @apply flex min-w-0 flex-col gap-2;

  &__header {
    @apply flex flex-wrap items-start justify-between gap-2;
  }

  &__title {
    @apply min-w-0 [overflow-wrap:anywhere];
  }

  &__confidence {
    @apply shrink-0;
  }

  &__customer {
    @apply flex min-w-0 items-center gap-1.5 text-sm text-neutral-700;
  }

  &__customer-icon {
    --vc-icon-color: var(--color-neutral-500);

    @apply shrink-0;
  }

  &__customer-link {
    @apply min-w-0 text-[--link-color] [overflow-wrap:anywhere] hover:text-[--link-hover-color];
  }

  &__action {
    @apply text-sm text-neutral-900 [overflow-wrap:anywhere];
  }

  &__reason {
    @apply text-sm text-neutral-700 [overflow-wrap:anywhere];
  }

  &__reason-label {
    @apply font-bold text-neutral-900;
  }

  &__evidence {
    @apply grid grid-cols-1 gap-2;

    @container (min-width: theme("containers.md")) {
      @apply grid-cols-2;
    }
  }
}
</style>
