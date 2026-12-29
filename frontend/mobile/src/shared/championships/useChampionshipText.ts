import { useTranslation } from "react-i18next";
import type { ChampionshipCard, Game } from "@/shared/api/championshipsApi";

export function useChampionshipText() {
  const { t, i18n } = useTranslation();

  // "2026-12-06" → "6 dekabr"
  const day = (date: string) => `${Number(date.slice(8))} ${t(`months.${date.slice(5, 7)}`)}`;

  return {
    day,

    name: ({ name }: ChampionshipCard) => name[i18n.language as keyof typeof name],

    // "6 – 21 dekabr", "1 dekabr – 28 fevral"
    dates({ startsOn, endsOn }: ChampionshipCard) {
      if (startsOn === endsOn) return day(startsOn);
      const isOneMonth = startsOn.slice(0, 7) === endsOn.slice(0, 7);
      return `${isOneMonth ? Number(startsOn.slice(8)) : day(startsOn)} – ${day(endsOn)}`;
    },

    status({ status, isOpen, isFull }: ChampionshipCard) {
      if (status !== "Registration") return t(`championships.statuses.${status}`);
      if (isOpen) return t("championships.statuses.Registration");
      return t(isFull ? "championships.statuses.Full" : "championships.statuses.Closed");
    },

    // "A qrupu · 1-ci tur", "1/2 final"
    stage({ stage, group, round }: Game, isLeague: boolean) {
      if (stage !== "Group") return t(`championships.stages.${stage}`);
      const tour = t("championships.round", { value: round });
      return isLeague ? tour : `${t("championships.group", { name: group })} · ${tour}`;
    },
  };
}
