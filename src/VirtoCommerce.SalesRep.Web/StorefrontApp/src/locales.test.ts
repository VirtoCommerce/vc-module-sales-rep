import { describe, expect, it } from "vitest";
import { createI18n } from "vue-i18n";
import enMessages from "./locales/en.json";
import ptMessages from "./locales/pt.json";

// `pt.json` serves pt-PT as well as pt-BR, and module messages are registered under the
// two-letter code, so every Portuguese store takes the leading slot at zero. European
// Portuguese files zero under CLDR `other`, so that slot carries the plural.
//
// vue-i18n's own factory is enough here: the host's CLDR plural rule defers to vue-i18n's default
// for messages with fewer than four forms, and every message below has three.
const PT_ZERO_FORMS: [string, string][] = [
  ["sales_rep.my_customers.table.orders_count", "0 pedidos"],
  ["sales_rep.hub.dashboard.stats.ordered_this_month", "0 compraram este mês"],
  ["sales_rep.hub.dashboard.stats.new_customers", "0 novos clientes"],
  ["sales_rep.hub.dashboard.stats.of_recent_orders", "de 0 criados nos últimos 7 dias"],
  ["sales_rep.hub.dashboard.stats.items_this_week", "0 itens esta semana"],
];

describe("pt plural forms", () => {
  it.each(["pt", "pt-PT", "pt-BR"])("renders the plural at zero on a %s store", (locale) => {
    const i18n = createI18n({ legacy: false, locale, fallbackLocale: "en", messages: { en: {} } });
    i18n.global.setLocaleMessage("pt", ptMessages);

    for (const [key, expected] of PT_ZERO_FORMS) {
      expect(i18n.global.t(key, { count: 0 }, 0)).toBe(expected);
    }
  });
});

type MessagesType = { [key: string]: string | MessagesType };

const LOCALES = import.meta.glob<MessagesType>(["./locales/*.json", "!./locales/en.json"], {
  eager: true,
  import: "default",
});

// Short labels can legitimately read the same in English; a sentence that does was left untranslated.
const MIN_UNTRANSLATED_LENGTH = 40;

function leaves(messages: MessagesType, prefix = ""): [string, string][] {
  return Object.entries(messages).flatMap(([key, value]) => {
    const path = prefix ? `${prefix}.${key}` : key;
    return typeof value === "string" ? [[path, value] as [string, string]] : leaves(value, path);
  });
}

const metricsOf = (messages: MessagesType) => (messages.sales_rep as MessagesType).metrics as MessagesType;
const enMetrics = new Map(leaves(metricsOf(enMessages)));

describe("metric dictionary translations", () => {
  it("covers every locale file", () => {
    expect(Object.keys(LOCALES)).toHaveLength(12);
  });

  // A missing key falls back to English silently, so only a test notices it.
  it.each(Object.entries(LOCALES))("%s has exactly the English keys", (_path, messages) => {
    expect(leaves(metricsOf(messages)).map(([key]) => key)).toEqual([...enMetrics.keys()]);
  });

  it.each(Object.entries(LOCALES))("%s translates every sentence", (_path, messages) => {
    const copies = leaves(metricsOf(messages))
      .filter(([key, text]) => text.length >= MIN_UNTRANSLATED_LENGTH && text === enMetrics.get(key))
      .map(([key]) => key);

    expect(copies).toEqual([]);
  });

  // vue-i18n reads these as message syntax; only the hint label carries a placeholder.
  it.each(Object.entries(LOCALES))("%s keeps message syntax out of the texts", (_path, messages) => {
    const withSyntax = leaves(metricsOf(messages))
      .filter(([key, text]) => /[{}@|$]/.test(key === "ui.hint_label" ? text.replace("{title}", "") : text))
      .map(([key]) => key);

    expect(withSyntax).toEqual([]);
  });
});

const assistantOf = (messages: MessagesType) => (messages.sales_rep as MessagesType).assistant as MessagesType;
const enAssistant = new Map(leaves(assistantOf(enMessages)));
// The only placeholders the assistant's texts take; anything else in braces would be read as message syntax.
const ASSISTANT_PLACEHOLDERS = /\{date\}/g;

describe("assistant translations", () => {
  it.each(Object.entries(LOCALES))("%s has exactly the English keys, in the English order", (_path, messages) => {
    expect(leaves(assistantOf(messages)).map(([key]) => key)).toEqual([...enAssistant.keys()]);
  });

  it.each(Object.entries(LOCALES))("%s translates every sentence", (_path, messages) => {
    const copies = leaves(assistantOf(messages))
      .filter(([key, text]) => text.length >= MIN_UNTRANSLATED_LENGTH && text === enAssistant.get(key))
      .map(([key]) => key);

    expect(copies).toEqual([]);
  });

  it.each([["en", enMessages], ...Object.entries(LOCALES)])(
    "%s keeps the English placeholders and no other message syntax",
    (_path, messages) => {
      const broken = leaves(assistantOf(messages as MessagesType))
        .filter(([key, text]) => {
          const placeholders = text.match(ASSISTANT_PLACEHOLDERS) ?? [];
          const expected = enAssistant.get(key)?.match(ASSISTANT_PLACEHOLDERS) ?? [];
          return placeholders.length !== expected.length || /[{}@|$]/.test(text.replace(ASSISTANT_PLACEHOLDERS, ""));
        })
        .map(([key]) => key);

      expect(broken).toEqual([]);
    },
  );
});
