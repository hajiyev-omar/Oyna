import { Moon, Sun } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { isDarkTheme, setDarkTheme } from "@/shared/lib/theme";

export function ThemeSwitcher() {
  const { t } = useTranslation();
  const [dark, setDark] = useState(isDarkTheme);

  function toggle() {
    setDarkTheme(!dark);
    setDark(!dark);
  }

  return (
    <button
      type="button"
      aria-label={t("common.darkTheme")}
      aria-pressed={dark}
      onClick={toggle}
      className="flex size-9 shrink-0 items-center justify-center rounded-[10px] bg-surface-muted text-text-secondary pointer-coarse:size-11"
    >
      {dark ? <Sun className="size-4.5" /> : <Moon className="size-4.5" />}
    </button>
  );
}
