<template>
  <VcModal :title="entry.title" class="metric-entry-modal" is-mobile-fullscreen>
    <MetricSections :sections="entry.sections" />
  </VcModal>
</template>

<script setup lang="ts">
import MetricSections from "./metric-sections.vue";
import type { MetricEntryType } from "../metric-dictionary";

interface IProps {
  entry: MetricEntryType;
}

defineProps<IProps>();
</script>
