<template>
  <VcPopover
    v-if="resolved"
    class="metric-hint"
    role="dialog"
    :aria-label="resolved.title"
    :shift-options="{ padding: 16 }"
    lazy
  >
    <template #default="{ triggerProps }">
      <VcButton
        v-bind="triggerProps"
        icon="circle-help"
        size="xxs"
        variant="ghost"
        color="neutral"
        :aria-label="t('sales_rep.metrics.ui.hint_label', { title: resolved.title })"
      />
    </template>

    <template #content="{ close }">
      <div class="metric-hint__panel">
        <VcDialog size="xs" dividers :auto-focus="false">
          <VcDialogHeader @close="close">{{ resolved.title }}</VcDialogHeader>

          <VcDialogContent>
            <MetricSections :sections="resolved.sections" />
          </VcDialogContent>
        </VcDialog>
      </div>
    </template>
  </VcPopover>
</template>

<script setup lang="ts">
import { computed, toRef } from "vue";
import { useI18n } from "vue-i18n";
import { metricSource, resolveMetricEntry } from "../metric-dictionary";
import MetricSections from "./metric-sections.vue";
import type { MetricEntryIdType } from "../metric-dictionary";

interface IProps {
  entry: MetricEntryIdType;
}

const props = defineProps<IProps>();

const { t, te } = useI18n();

const entry = toRef(props, "entry");
const source = metricSource();

const resolved = computed(() => resolveMetricEntry(entry.value, source, { t, te }));
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.metric-hint {
  @apply inline-flex shrink-0 self-center;

  &__panel {
    @apply w-80 max-w-[calc(100vw-2rem)];
  }
}
</style>
