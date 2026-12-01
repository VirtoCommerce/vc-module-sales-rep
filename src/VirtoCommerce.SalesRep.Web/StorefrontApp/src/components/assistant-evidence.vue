<template>
  <li class="assistant-evidence">
    <span v-if="label" class="assistant-evidence__label">
      {{ label }}

      <MetricHint v-if="figure?.entry" :entry="figure.entry" :label="label" />
    </span>

    <span class="assistant-evidence__value">{{ evidence.value }}</span>

    <span v-if="evidence.period" class="assistant-evidence__period">{{ evidence.period }}</span>
  </li>
</template>

<script setup lang="ts">
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { assistantFigure } from "../assistant";
import MetricHint from "./metric-hint.vue";
import type { AssistantEvidenceType } from "../assistant";

interface IProps {
  evidence: AssistantEvidenceType;
}

const props = defineProps<IProps>();

const { t } = useI18n();

const figure = computed(() => assistantFigure(props.evidence.metric));
const label = computed(() => (figure.value ? t(figure.value.labelKey) : ""));
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.assistant-evidence {
  @apply flex min-w-0 flex-col gap-0.5 rounded-[--vc-radius] bg-neutral-50 px-3 py-2;

  &__label {
    @apply flex items-center gap-1 text-xs text-neutral-600;
  }

  &__value {
    @apply text-sm font-bold text-neutral-900 [overflow-wrap:anywhere];
  }

  &__period {
    @apply text-xs text-neutral-600 [overflow-wrap:anywhere];
  }
}
</style>
