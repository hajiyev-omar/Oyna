import { useTranslation } from "react-i18next";
import type { Match } from "@/shared/api/matchesApi";
import { useDuration } from "@/shared/lib/useDuration";
import { useSecondsLeft } from "@/shared/lib/useSecondsLeft";

// What it costs to leave the match now. The clock of the phone can be wrong, so clockShift corrects it.
export function useLeaveTerms(match: Match, userId: string, clockShift: number) {
  const { t } = useTranslation();
  const duration = useDuration();
  const secondsToStart = useSecondsLeft(Date.parse(match.startsAt) + clockShift);
  const freeSeconds = useSecondsLeft(Date.parse(match.freeLeaveUntil) + clockShift);

  // A friend who was written in without being asked never pays for leaving.
  const isWrittenIn = match.players.some((player) => player.id === userId && player.isWrittenIn);
  const freeHours = (Date.parse(match.startsAt) - Date.parse(match.freeLeaveUntil)) / 3_600_000;

  return {
    isFree: freeSeconds > 0 || isWrittenIn,
    timeLeft: duration(secondsToStart),
    freeTime: t("lobby.hours", { value: freeHours }),
  };
}
