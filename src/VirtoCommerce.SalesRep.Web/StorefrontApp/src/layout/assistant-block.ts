import { defineAsyncComponent, markRaw } from "vue";
import { ASSISTANT_BLOCK_ID } from "../constants";
import type { BlockType } from "@vc-frontend/core";

const SalesRepAssistant = markRaw(defineAsyncComponent(() => import("../components/sales-rep-assistant.vue")));

// Last in the wide column: an answer is paragraphs of text, and on demand, so it must push nothing a rep reads daily down.
export const assistantBlock: BlockType = {
  id: ASSISTANT_BLOCK_ID,
  region: "mainLeft",
  titleKey: "sales_rep.assistant.title",
  order: 40,
  component: SalesRepAssistant,
};
