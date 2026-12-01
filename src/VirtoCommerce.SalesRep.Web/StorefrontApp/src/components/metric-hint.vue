<template>
  <span v-if="resolved" class="metric-hint">
    <VcButton
      icon="circle-help"
      size="xxs"
      variant="ghost"
      color="neutral"
      aria-haspopup="dialog"
      :aria-label="t('sales_rep.metrics.ui.hint_label', { title: label })"
      @click="open"
    />
  </span>
</template>

<script setup lang="ts">
import { computed, toRef } from "vue";
import { useI18n } from "vue-i18n";
import { useModal } from "@vc-frontend/core";
import { metricSource, resolveMetricEntry } from "../metric-dictionary";
import MetricEntryModal from "./metric-entry-modal.vue";
import type { MetricEntryIdType } from "../metric-dictionary";

interface IProps {
  entry: MetricEntryIdType;
  /** The row's own label: rows sharing an entry still need distinct names. */
  label: string;
}

const props = defineProps<IProps>();

const { t, te } = useI18n();
const { openModal } = useModal();

const entry = toRef(props, "entry");
const source = metricSource();

const resolved = computed(() => resolveMetricEntry(entry.value, source, { t, te }));

function open(event: MouseEvent): void {
  if (!resolved.value) {
    return;
  }

  openModal({
    component: MetricEntryModal,
    props: { entry: resolved.value },
    // Safari does not focus a clicked button, so the host would hand focus back to the page body.
    triggerElement: event.currentTarget as HTMLElement,
  });
}
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.metric-hint {
  // No height of its own: the button overflows it, so the row keeps the height of its text.
  @apply inline-flex h-0 shrink-0 items-center self-center;
}
</style>
