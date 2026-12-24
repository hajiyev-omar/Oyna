import i18n from "i18next";
import { initReactI18next } from "react-i18next";
import { az } from "@/shared/i18n/locales/az";
import { en } from "@/shared/i18n/locales/en";
import { ru } from "@/shared/i18n/locales/ru";

i18n.use(initReactI18next).init({
  resources: {
    en: { translation: en },
    az: { translation: az },
    ru: { translation: ru },
  },
  lng: localStorage.getItem("language") ?? "en",
  fallbackLng: "en",
  interpolation: { escapeValue: false },
});

export default i18n;
