<template>
  <VcModal :title="label" class="metric-entry-modal" is-mobile-fullscreen>
    <!-- Rows that share an entry open it under their own label, so the entry is named when it reads differently. -->
    <VcTypography v-if="entry.title !== label" tag="h3" variant="h6" class="metric-entry-modal__entry-title">
      {{ entry.title }}
    </VcTypography>

    <MetricSections :sections="entry.sections" />
  </VcModal>
</template>

<script setup lang="ts">
import MetricSections from "./metric-sections.vue";
import type { MetricEntryType } from "../metric-dictionary";

interface IProps {
  entry: MetricEntryType;
  label: string;
}

defineProps<IProps>();
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.metric-entry-modal {
  &__entry-title {
    @apply mb-3;
  }
}
</style>
