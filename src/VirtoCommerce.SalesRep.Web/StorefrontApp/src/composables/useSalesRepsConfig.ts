import { useModuleSettings, useUser } from "@vc-frontend/core";
import {
  ANALYTICS_ENABLED_KEY,
  ANALYTICS_MODULE_ID,
  ASSISTANT_ENABLED_KEY,
  ENABLED_KEY,
  GOOGLE_ANALYTICS_MODULE_ID,
  MARKETING_MODULE_ID,
  MODULE_ID,
  SALES_REP_ACCESS_PERMISSION,
  SALES_REP_ASSISTANT_PERMISSION,
  TASK_MANAGEMENT_MODULE_ID,
  TRACKED_ACTIVITY_SOURCE_KEY,
  TRACKED_ACTIVITY_SOURCE_PLATFORM,
} from "../constants";

// The Sales reps feature is gated by the backend module's storefront setting
// `SalesRep.Enabled` (VirtoCommerce.SalesRep, Boolean, default true). When the module
// isn't installed the storefront receives no settings for it, so isEnabled() returns
// false and the page/menu link stay hidden — same result as an explicit opt-out.
export function isSalesRepsEnabled(): boolean {
  return useModuleSettings(MODULE_ID).isEnabled(ENABLED_KEY);
}

// Single source of truth for "the caller may act as a Sales Rep", so rep-only surfaces cannot drift apart.
export function isSalesRepUser(): boolean {
  return isSalesRepsEnabled() && useUser().checkPermissions(SALES_REP_ACCESS_PERMISSION);
}

// Tasks (VCST-5732) ride on vc-module-task-management, which declares no storefront setting of its own —
// so "installed" IS "enabled". The store's module list carries every installed module (XAPI.Security.
// ReturnModuleVersion, default true, appends the ones without public settings), and hasModuleSettings is a
// presence check on the id, not on having settings. Module absent or disabled => no entry => hidden, and
// the backend independently answers empty, so nothing half-renders.
export function isSalesRepTasksEnabled(): boolean {
  return isSalesRepUser() && useModuleSettings(TASK_MANAGEMENT_MODULE_ID).hasModuleSettings.value;
}

// Whether the store reads its tracked activity from the platform's own analytics store, as far as the storefront can
// tell: the backend also needs that store to be available for the store (a PostgreSQL platform, a store id) and
// otherwise reads Google Analytics, so this can say "platform" while the figures come from Google Analytics.
export function isTrackedActivityFromPlatform(): boolean {
  return (
    useModuleSettings(MODULE_ID).getSettingValue(TRACKED_ACTIVITY_SOURCE_KEY) === TRACKED_ACTIVITY_SOURCE_PLATFORM &&
    useModuleSettings(ANALYTICS_MODULE_ID).isEnabled(ANALYTICS_ENABLED_KEY)
  );
}

// Tracked activity, gated the same way on the module that feeds it: absent or disabled => no entry => the hub leaves
// its tracked parts out rather than showing them unavailable. Storefront tagging is the host's own and goes on
// either way.
export function isSalesRepAnalyticsEnabled(): boolean {
  return (
    isSalesRepUser() &&
    (isTrackedActivityFromPlatform() || useModuleSettings(GOOGLE_ANALYTICS_MODULE_ID).hasModuleSettings.value)
  );
}

// Coupons (VCST-6158) ride on vc-module-marketing the same way: present in the store's module list => enabled.
export function isSalesRepCouponsEnabled(): boolean {
  return isSalesRepUser() && useModuleSettings(MARKETING_MODULE_ID).hasModuleSettings.value;
}

// The AI assistant (VCST-7003): off by default per store, and a paid feature granted per role. The setting arrives with
// the store's settings and the permission with the user, both loaded before init(), so neither costs a request.
export function isSalesRepAssistantEnabled(): boolean {
  return (
    isSalesRepUser() &&
    useModuleSettings(MODULE_ID).isEnabled(ASSISTANT_ENABLED_KEY) &&
    useUser().checkPermissions(SALES_REP_ASSISTANT_PERMISSION)
  );
}
