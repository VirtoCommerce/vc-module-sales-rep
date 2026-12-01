<template>
  <div class="sales-rep-dashboard">
    <VcTypography class="sales-rep-dashboard__title" tag="h1">
      {{ t("sales_rep.hub.dashboard.page.title") }}
    </VcTypography>

    <MetricGlossary
      class="sales-rep-dashboard__glossary"
      page="dashboard"
      :layout="layout"
      :hidden-entries="overdueCount ? [] : HIDDEN_WITHOUT_OVERDUE"
    />

    <LayoutSurface :layout="layout" :cards="cards" />
  </div>
</template>

<script setup lang="ts">
import { useI18n } from "vue-i18n";
import { LayoutSurface, useLayout } from "@vc-frontend/core";
import MetricGlossary from "../components/metric-glossary.vue";
import { useSalesRepDashboardWidgets } from "../composables/useSalesRepDashboardWidgets";
import { useSalesRepOverdueTaskCount } from "../composables/useSalesRepOverdueTaskCount";
import { DASHBOARD_LAYOUT_SCOPE } from "../constants";
import type { MetricEntryIdType } from "../metric-dictionary";

// The tasks widget shows its overdue notice only above zero.
const HIDDEN_WITHOUT_OVERDUE: readonly MetricEntryIdType[] = ["overdue_tasks"];

const { t } = useI18n();

// The page owns the layout: the host's surface renders it, and the statistics queries are shaped from the
// same object, so the stat row and the queries behind it can never disagree on what is shown.
const layout = useLayout(DASHBOARD_LAYOUT_SCOPE);
const { cards } = useSalesRepDashboardWidgets(layout);
// cache-only: the tasks widget already fetches this count, the page must not add a request.
const { overdueCount } = useSalesRepOverdueTaskCount("cache-only");
</script>

<style lang="scss">
// @apply: module is self-contained as an MF remote (no global utility layer).
.sales-rep-dashboard {
  @apply flex flex-col gap-5;

  &__title {
    @apply [word-break:break-word];
  }

  &__glossary {
    @apply -mt-4;
  }
}
</style>
