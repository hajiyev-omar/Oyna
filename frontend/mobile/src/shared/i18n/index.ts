import i18n from "i18next";
import { initReactI18next } from "react-i18next";
import { getSavedLanguage } from "@/shared/lib/language";
import { az } from "./locales/az";
import { en } from "./locales/en";
import { ru } from "./locales/ru";

i18n.use(initReactI18next).init({
  resources: {
    az: { translation: az },
    ru: { translation: ru },
    en: { translation: en },
  },
  lng: getSavedLanguage() ?? "az",
  fallbackLng: "az",
  interpolation: { escapeValue: false },
});
