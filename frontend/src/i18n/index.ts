import { useSyncExternalStore } from 'react';
import en from './en';
import ar from './ar';

export type Lang = 'fr' | 'en' | 'ar';
export const LANGS: { code: Lang; label: string }[] = [
  { code: 'fr', label: 'Français' },
  { code: 'en', label: 'English' },
  { code: 'ar', label: 'العربية' },
];

/** Translations keyed by the French text (French is the source language). */
const dictionaries: Record<Exclude<Lang, 'fr'>, Record<string, string>> = { en, ar };
const STORAGE_KEY = 'pms_lang';

function initial(): Lang {
  const saved = localStorage.getItem(STORAGE_KEY);
  if (saved === 'fr' || saved === 'en' || saved === 'ar') return saved;
  const browser = navigator.language.slice(0, 2);
  return browser === 'en' || browser === 'ar' ? browser : 'fr';
}

let current: Lang = initial();
const listeners = new Set<() => void>();

function applyToDocument(lang: Lang) {
  document.documentElement.lang = lang;
  document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr';
}
applyToDocument(current);

export function getLang(): Lang {
  return current;
}

export function setLang(lang: Lang) {
  if (lang === current) return;
  current = lang;
  localStorage.setItem(STORAGE_KEY, lang);
  applyToDocument(lang);
  listeners.forEach((l) => l());
}

/** Re-renders the caller when the language changes. */
export function useLang(): Lang {
  return useSyncExternalStore(
    (cb) => { listeners.add(cb); return () => listeners.delete(cb); },
    () => current,
  );
}

/**
 * Translates a French UI text into the current language. `{name}` placeholders are
 * replaced from `vars`. Unknown texts fall back to French.
 */
export function t(fr: string, vars?: Record<string, string | number>): string {
  const text = current === 'fr' ? fr : dictionaries[current][fr] ?? fr;
  return vars ? text.replace(/\{(\w+)\}/g, (_, k: string) => String(vars[k] ?? '')) : text;
}

/** Locale for numbers and dates. */
export function locale(): string {
  return current === 'ar' ? 'ar-DZ' : current === 'en' ? 'en-GB' : 'fr-FR';
}
