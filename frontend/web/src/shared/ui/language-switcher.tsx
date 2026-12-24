import { useTranslation } from "react-i18next";
import { LANGUAGES, setLanguage } from "@/shared/i18n";
import { cn } from "@/shared/lib/utils";

export function LanguageSwitcher() {
  const { t, i18n } = useTranslation();

  return (
    <div
      role="group"
      aria-label={t("common.language")}
      className="flex shrink-0 gap-0.5 rounded-[10px] bg-surface-muted p-0.75"
    >
      {LANGUAGES.map((code) => (
        <button
          key={code}
          type="button"
          aria-pressed={i18n.language === code}
          onClick={() => setLanguage(code)}
          className={cn(
            "h-7.5 rounded-lg px-2.5 pointer-coarse:h-11 pointer-coarse:px-3.5 text-[13px] font-semibold text-text-secondary",
            i18n.language === code && "bg-surface text-foreground",
          )}
        >
          {code.toUpperCase()}
        </button>
      ))}
    </div>
  );
}
