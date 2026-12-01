<template>
  <div class="customer-profile">
    <VcBreadcrumbs :items="breadcrumbs" />

    <!-- A failed read gets its own wording: a server error must not read as "this customer isn't yours".
         `icon` belongs to the not-found branch; the error variant brings its own illustration. -->
    <VcEmptyView
      v-if="failed || notFound"
      :text="failed ? t('sales_rep.customer_profile.load_failed') : t('sales_rep.customer_profile.not_found')"
      :variant="failed ? 'error' : 'empty'"
      icon="outline-404"
    >
      <template #button>
        <VcButton :to="{ name: myCustomersRouteName }" prepend-icon="arrow-left">
          {{ t("sales_rep.customer_profile.back_to_customers") }}
        </VcButton>
      </template>
    </VcEmptyView>

    <template v-else>
      <div class="customer-profile__hero">
        <div class="customer-profile__name-row">
          <!-- Organization icon; a neutral mark stands in when the org has no icon set. -->
          <span class="customer-profile__logo">
            <VcImage v-if="customer?.iconUrl" :src="customer.iconUrl" :alt="title" class="customer-profile__logo-img" />

            <VcIcon v-else name="office-building" aria-hidden="true" />
          </span>

          <VcTypography tag="h1" class="customer-profile__title">
            {{ title }}
          </VcTypography>
        </div>

        <!-- Only fields the backend returns; the design's account # / "Assigned to" have no source yet. -->
        <p v-if="meta" class="customer-profile__meta">{{ meta }}</p>

        <MetricGlossary
          class="customer-profile__glossary"
          page="customer_profile"
          :layout="layout"
          :hidden-entries="hiddenEntries"
        />
      </div>

      <!-- Below xl the page is one column, so the edit button moves to the very end instead. -->
      <LayoutSurface
        :layout="layout"
        :cards="cards"
        :block-props="blockProps"
        :edit-button-placement="isCompact ? 'end' : 'mainColumn'"
      />
    </template>
  </div>
</template>

<script setup lang="ts">
import { breakpointsTailwind, useBreakpoints } from "@vueuse/core";
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { LayoutSurface, ROUTES, useBreadcrumbs, useLayout, usePageHead } from "@vc-frontend/core";
import MetricGlossary from "../components/metric-glossary.vue";
import { useSalesRepCustomer } from "../composables/useSalesRepCustomer";
import { useSalesRepCustomerActivitySummary } from "../composables/useSalesRepCustomerActivitySummary";
import { useSalesRepCustomerWidgets } from "../composables/useSalesRepCustomerWidgets";
import { CUSTOMER_PROFILE_LAYOUT_SCOPE, DASHBOARD_ROUTE_NAME, MY_CUSTOMERS_ROUTE_NAME } from "../constants";
import { TRACKED_METRIC_ENTRIES } from "../metric-dictionary";

interface IProps {
  organizationId: string;
}

const props = defineProps<IProps>();

// The page owns the layout: the host's surface renders it and the cards' queries are shaped from the same object.
const layout = useLayout(CUSTOMER_PROFILE_LAYOUT_SCOPE);

// The aside splits off at xl; below that the page is a single column and the button belongs at its end.
const isCompact = useBreakpoints(breakpointsTailwind).smaller("xl");

const { t } = useI18n();
const { customer, loading, failed, notFound } = useSalesRepCustomer(() => props.organizationId);
// The cards' figures wait for the customer: the read decides whether the organization is the rep's, so an unserved
// or unknown one, or one that failed to load, never gets a statistics request. Every link to a profile comes from
// another page, so the page mounts afresh for each customer and an earlier customer's read never opens the gate.
const { cards } = useSalesRepCustomerWidgets(
  {
    settled: computed(() => layout.settled.value && Boolean(customer.value)),
    editing: layout.editing,
    visibleIn: layout.visibleIn,
  },
  () => props.organizationId,
);
const blockProps = computed(() => ({ organizationId: props.organizationId }));
// cache-only: the activity widget fetches the summary; without analytics it shows no tracked rows to explain.
const { summary: activitySummary } = useSalesRepCustomerActivitySummary(() => props.organizationId, "cache-only");
const hiddenEntries = computed(() =>
  activitySummary.value?.isAnalyticsAvailable === false ? TRACKED_METRIC_ENTRIES : [],
);

const myCustomersRouteName = MY_CUSTOMERS_ROUTE_NAME;

// Org name once resolved; neutral label while loading to avoid a header jump.
const title = computed(
  () => customer.value?.organizationName || (loading.value ? t("sales_rep.customer_profile.loading") : ""),
);

const meta = computed(() => [customer.value?.accountType, customer.value?.shipTo].filter(Boolean).join(" · "));

usePageHead({
  title: computed(() => customer.value?.organizationName || t("sales_rep.hub.title")),
});

const breadcrumbs = useBreadcrumbs(() => [
  { title: t("common.links.account"), route: { name: ROUTES.ACCOUNT.NAME } },
  { title: t("sales_rep.hub.title"), route: { name: DASHBOARD_ROUTE_NAME } },
  { title: t("sales_rep.my_customers.page.title"), route: { name: MY_CUSTOMERS_ROUTE_NAME } },
  { title: customer.value?.organizationName ?? "" },
]);
</script>

<style lang="scss">
.customer-profile {
  &__hero {
    @apply flex flex-col;
  }

  &__name-row {
    @apply flex items-center gap-4;
  }

  &__logo {
    --vc-icon-size: 1.5rem;

    @apply flex size-11 flex-none items-center justify-center overflow-hidden rounded-md border border-neutral-200 bg-additional-50 text-neutral-400;
  }

  &__logo-img {
    @apply size-full object-contain;
  }

  &__title {
    @apply [word-break:break-word];
  }

  &__meta {
    @apply mt-1.5 text-sm text-neutral-500;
  }

  &__glossary {
    @apply mt-1.5;
  }
}
</style>
