import { useTranslation } from "react-i18next";
import { addDays, bakuDay, bakuTime, dayName, formatDay } from "./format";
import { useToday } from "./useToday";

// "Today · 21:00", "Tomorrow · 21:00" or "Sat, 02.01 · 21:00"
export function useDayLabel() {
  const { t } = useTranslation();
  const today = useToday();

  return (time: string) => {
    const day = bakuDay(time);
    const label =
      day === today
        ? t("fields.today")
        : day === addDays(today, 1)
          ? t("fields.tomorrow")
          : `${t(`shortDays.${dayName(day)}`)}, ${formatDay(day)}`;
    return `${label} · ${bakuTime(time)}`;
  };
}
