import type { SalesRepAssistantAdviceQuery } from "./api/graphql/types";
import type { MetricEntryIdType } from "./metric-dictionary";

export const ASSISTANT_GOALS = ["repeat-orders", "average-order-value", "win-back", "search-gaps"] as const;

export type AssistantGoalType = (typeof ASSISTANT_GOALS)[number];

export const ASSISTANT_GOAL_LABEL_KEYS: Record<AssistantGoalType, string> = {
  "repeat-orders": "sales_rep.assistant.goals.repeat_orders",
  "average-order-value": "sales_rep.assistant.goals.average_order_value",
  "win-back": "sales_rep.assistant.goals.win_back",
  "search-gaps": "sales_rep.assistant.goals.search_gaps",
};

export const ASSISTANT_SEARCH_GAPS_GOAL: AssistantGoalType = "search-gaps";

// The wire statuses of salesRepAssistantAdvice; `pending` never reaches the view, the composable asks again instead.
export const ASSISTANT_STATUS = {
  ok: "ok",
  pending: "pending",
  noData: "no_data",
  limitReached: "limit_reached",
  unavailable: "unavailable",
} as const;

export const ASSISTANT_ACTIVITY_SOURCE_NONE = "none";

export type AssistantAdviceType = NonNullable<SalesRepAssistantAdviceQuery["salesRepAssistantAdvice"]>;
export type AssistantRecommendationType = AssistantAdviceType["recommendations"][number];
export type AssistantEvidenceType = AssistantRecommendationType["evidence"][number];

export type AssistantFigureType = {
  labelKey: string;
  entry?: MetricEntryIdType;
};

// The backend names its figures without knowing the dictionary; the mapping to labels and entries is the plugin's.
const ASSISTANT_FIGURES: Record<string, AssistantFigureType> = {
  customers: { labelKey: "sales_rep.assistant.figures.customers", entry: "my_customers" },
  assigned: { labelKey: "sales_rep.assistant.figures.assigned" },
  order_count: { labelKey: "sales_rep.assistant.figures.order_count", entry: "reporting_orders" },
  order_total: { labelKey: "sales_rep.assistant.figures.order_total", entry: "reporting_sales" },
  average_order_value: { labelKey: "sales_rep.assistant.figures.average_order_value", entry: "avg_order_value" },
  largest_order: { labelKey: "sales_rep.assistant.figures.largest_order" },
  last_order: { labelKey: "sales_rep.assistant.figures.last_order", entry: "customers_last_order" },
  order_gap: { labelKey: "sales_rep.assistant.figures.order_gap" },
  // No entry for the next two: the dictionary explains an order total and all-time visits, not counts and 30 days.
  ytd_vs_last_year: { labelKey: "sales_rep.assistant.figures.ytd_vs_last_year" },
  visits: { labelKey: "sales_rep.assistant.figures.visits" },
  searches: { labelKey: "sales_rep.assistant.figures.searches", entry: "customer_searches" },
  search_no_results: { labelKey: "sales_rep.assistant.figures.search_no_results", entry: "customer_searches" },
  product_views: { labelKey: "sales_rep.assistant.figures.product_views", entry: "customer_product_views" },
  open_cart: { labelKey: "sales_rep.assistant.figures.open_cart", entry: "active_carts" },
  overdue_tasks: { labelKey: "sales_rep.assistant.figures.overdue_tasks", entry: "overdue_tasks" },
};

/** Undefined for an id the plugin does not know: the figure is then shown with its value alone. */
export function assistantFigure(metric: string): AssistantFigureType | undefined {
  // Own keys only: a server string such as "constructor" must not resolve through the prototype.
  return Object.hasOwn(ASSISTANT_FIGURES, metric) ? ASSISTANT_FIGURES[metric] : undefined;
}

const ASSISTANT_CONFIDENCE_LABEL_KEYS: Record<string, string> = {
  low: "sales_rep.assistant.confidence.low",
  medium: "sales_rep.assistant.confidence.medium",
  high: "sales_rep.assistant.confidence.high",
};

export function assistantConfidenceLabelKey(confidence: string): string | undefined {
  return Object.hasOwn(ASSISTANT_CONFIDENCE_LABEL_KEYS, confidence)
    ? ASSISTANT_CONFIDENCE_LABEL_KEYS[confidence]
    : undefined;
}
