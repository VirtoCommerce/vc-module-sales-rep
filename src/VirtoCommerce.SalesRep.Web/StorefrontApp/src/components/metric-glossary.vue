<template>
  <div v-if="entries.length" class="metric-glossary">
    <VcButton size="xs" variant="ghost" prepend-icon="circle-help" @click="opened = true">
      {{ t("sales_rep.metrics.ui.glossary_button") }}
    </VcButton>

    <VcModal
      v-if="opened"
      :title="t('sales_rep.metrics.ui.glossary_title')"
      is-mobile-fullscreen
      @close="opened = false"
    >
      <div class="metric-glossary__entries">
        <section v-for="item in entries" :key="item.id" class="metric-glossary__entry">
          <h3 class="metric-glossary__entry-title">{{ item.title }}</h3>

          <MetricSections :sections="item.sections" />
        </section>
      </div>
    </VcModal>
  </div>
</template>

<script setup lang="ts">
import { computed, ref, toRef } from "vue";
import { useI18n } from "vue-i18n";
import { metricSource, pageMetricEntries, resolveMetricEntry } from "../metric-dictionary";
import MetricSections from "./metric-sections.vue";
import type { MetricEntryType, MetricPageType } from "../metric-dictionary";
import type { LayoutVisibilityType } from "@vc-frontend/core";

interface IProps {
  page: MetricPageType;
  layout?: Pick<LayoutVisibilityType, "visibleIn">;
}

const props = defineProps<IProps>();

const { t, te } = useI18n();

const page = toRef(props, "page");
const layout = toRef(props, "layout");
const source = metricSource();

const opened = ref(false);

const visibleBlocks = computed(() => {
  const visibleIn = layout.value?.visibleIn;
  return visibleIn
    ? new Set([...visibleIn("statistics"), ...visibleIn("mainLeft"), ...visibleIn("mainRight")])
    : undefined;
});

const entries = computed(() =>
  pageMetricEntries(page.value, { visibleBlocks: visibleBlocks.value, source })
    .map((id) => resolveMetricEntry(id, source, { t, te }))
    .filter((item): item is MetricEntryType => item !== undefined),
);
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.metric-glossary {
  @apply flex self-start;

  &__entries {
    @apply flex flex-col gap-6;
  }

  &__entry-title {
    @apply mb-2 text-base font-bold text-neutral-950;
  }
}
</style>
