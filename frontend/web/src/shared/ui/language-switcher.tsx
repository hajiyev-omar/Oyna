import { useTranslation } from "react-i18next";
import { Button } from "@/shared/ui/button";

const LANGUAGES = ["az", "ru", "en"];

export function LanguageSwitcher() {
  const { i18n } = useTranslation();

  function changeLanguage(code: string) {
    i18n.changeLanguage(code);
    localStorage.setItem("language", code);
  }

  return (
    <div className="flex gap-1">
      {LANGUAGES.map((code) => (
        <Button
          key={code}
          type="button"
          size="sm"
          variant={i18n.language === code ? "secondary" : "ghost"}
          onClick={() => changeLanguage(code)}
        >
          {code.toUpperCase()}
        </Button>
      ))}
    </div>
  );
}
