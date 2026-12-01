<template>
  <div v-if="entries.length" class="metric-glossary">
    <VcButton
      size="xs"
      variant="ghost"
      color="secondary"
      prepend-icon="circle-help"
      aria-haspopup="dialog"
      @click="open"
    >
      {{ t("sales_rep.metrics.ui.glossary_button") }}
    </VcButton>
  </div>
</template>

<script setup lang="ts">
import { computed, toRef } from "vue";
import { useI18n } from "vue-i18n";
import { useModal } from "@vc-frontend/core";
import { metricSource, pageMetricEntries, resolveMetricEntry } from "../metric-dictionary";
import MetricGlossaryModal from "./metric-glossary-modal.vue";
import type { MetricEntryIdType, MetricEntryType, MetricPageType } from "../metric-dictionary";
import type { LayoutVisibilityType } from "@vc-frontend/core";

interface IProps {
  page: MetricPageType;
  layout?: Pick<LayoutVisibilityType, "visibleIn">;
  /** Figures the page shows only in some states, currently hidden. */
  hiddenEntries?: readonly MetricEntryIdType[];
}

const props = defineProps<IProps>();

const { t, te } = useI18n();
const { openModal } = useModal();

const page = toRef(props, "page");
const layout = toRef(props, "layout");
const hiddenEntries = toRef(props, "hiddenEntries");
const source = metricSource();

const visibleBlocks = computed(() => {
  const visibleIn = layout.value?.visibleIn;
  return visibleIn
    ? new Set([...visibleIn("statistics"), ...visibleIn("mainLeft"), ...visibleIn("mainRight")])
    : undefined;
});

const entries = computed(() =>
  pageMetricEntries(page.value, { visibleBlocks: visibleBlocks.value, source })
    .filter((id) => !hiddenEntries.value?.includes(id))
    .map((id) => resolveMetricEntry(id, source, { t, te }))
    .filter((item): item is MetricEntryType => item !== undefined),
);

function open(event: MouseEvent): void {
  openModal({
    component: MetricGlossaryModal,
    props: { entries: entries.value },
    // Safari does not focus a clicked button, so the host would hand focus back to the page body.
    triggerElement: event.currentTarget as HTMLElement,
  });
}
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.metric-glossary {
  @apply flex self-start;
}
</style>
