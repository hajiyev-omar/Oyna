import { getItem, setItem } from "./storage";

const KEY = "language";

export const languages = [
  { code: "az", name: "Azərbaycan dili" },
  { code: "ru", name: "Русский" },
  { code: "en", name: "English" },
];

// null means that the app is opened for the first time.
export const getSavedLanguage = () => getItem(KEY);
export const saveLanguage = (code: string) => setItem(KEY, code);
