import { useTranslation } from "react-i18next";
import { useGetMatchQuery } from "@/shared/api/matchesApi";
import { bakuDay, dayName, formatDay } from "@/shared/lib/format";

// "Sat, 07.11 · Yasamal Arena" for the header. Empty until the match is loaded.
export function useMatchTitle(id: string, userId: string) {
  const { t } = useTranslation();
  const { data } = useGetMatchQuery({ id, userId }, { skip: !userId });
  if (!data) return undefined;

  const day = bakuDay(data.startsAt);
  return `${t(`shortDays.${dayName(day)}`)}, ${formatDay(day)} · ${data.field.complexName}`;
}
