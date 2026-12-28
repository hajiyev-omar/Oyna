import i18n from "i18next";
import { initReactI18next } from "react-i18next";
import { az } from "@/shared/i18n/locales/az";
import { en } from "@/shared/i18n/locales/en";
import { ru } from "@/shared/i18n/locales/ru";

export const LANGUAGES = ["az", "ru", "en"] as const;

i18n.use(initReactI18next).init({
  resources: {
    az: { translation: az },
    ru: { translation: ru },
    en: { translation: en },
  },
  lng: localStorage.getItem("language") ?? "az",
  fallbackLng: "az",
  interpolation: { escapeValue: false },
});
document.documentElement.lang = i18n.language;

export function setLanguage(code: (typeof LANGUAGES)[number]) {
  void i18n.changeLanguage(code);
  localStorage.setItem("language", code);
  document.documentElement.lang = code;
}

export default i18n;
