<template>
  <VcModal :title="t('sales_rep.metrics.ui.glossary_title')" class="metric-glossary-modal" is-mobile-fullscreen>
    <div class="metric-glossary-modal__entries">
      <section v-for="item in entries" :key="item.id" class="metric-glossary-modal__entry">
        <h3 class="metric-glossary-modal__entry-title">{{ item.title }}</h3>

        <MetricSections :sections="item.sections" />
      </section>
    </div>
  </VcModal>
</template>

<script setup lang="ts">
import { useI18n } from "vue-i18n";
import MetricSections from "./metric-sections.vue";
import type { MetricEntryType } from "../metric-dictionary";

interface IProps {
  entries: MetricEntryType[];
}

defineProps<IProps>();

const { t } = useI18n();
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.metric-glossary-modal {
  &__entries {
    @apply flex flex-col gap-6;
  }

  &__entry-title {
    @apply mb-2 text-base font-bold text-neutral-950;
  }
}
</style>
