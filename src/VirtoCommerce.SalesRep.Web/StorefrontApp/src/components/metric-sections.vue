<template>
  <dl class="metric-sections">
    <div v-for="section in sections" :key="section.field" class="metric-sections__section">
      <dt class="metric-sections__heading">{{ t(`sales_rep.metrics.ui.sections.${section.field}`) }}</dt>

      <dd class="metric-sections__text">{{ section.text }}</dd>
    </div>
  </dl>
</template>

<script setup lang="ts">
import { useI18n } from "vue-i18n";
import type { MetricSectionType } from "../metric-dictionary";

interface IProps {
  sections: MetricSectionType[];
}

defineProps<IProps>();

const { t } = useI18n();
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.metric-sections {
  @apply flex flex-col gap-3;

  &__heading {
    @apply text-xs font-bold text-neutral-600;
  }

  &__text {
    @apply mt-0.5 text-sm text-neutral-800;
  }
}
</style>
