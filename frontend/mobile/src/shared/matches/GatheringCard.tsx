import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { Match } from "@/shared/api/matchesApi";
import { bakuDay, bakuTime, formatDay } from "@/shared/lib/format";
import { useSecondsLeft } from "@/shared/lib/useSecondsLeft";

interface Props {
  match: Match;
  // How much the clock of the phone is ahead of the server, in milliseconds.
  clockShift: number;
}

export function GatheringCard({ match, clockShift }: Props) {
  const { t } = useTranslation();
  const { capacity, takenSeats, gathering } = match;
  const secondsLeft = useSecondsLeft(Date.parse(gathering.deadline) + clockShift);
  const secondsToStart = useSecondsLeft(Date.parse(match.startsAt) + clockShift);

  const isFull = takenSeats >= capacity;
  const isFinished = match.status === "Finished";
  const isPlaying = !isFinished && secondsToStart === 0;

  const deadlineDay = bakuDay(gathering.deadline);
  const deadline =
    deadlineDay === bakuDay(match.startsAt)
      ? bakuTime(gathering.deadline)
      : `${formatDay(deadlineDay)}, ${bakuTime(gathering.deadline)}`;

  function timeLeft() {
    // The last minute is shown as one minute, not as zero.
    const minutes = Math.ceil(secondsLeft / 60);
    const days = Math.floor(minutes / 1440);
    const hours = Math.floor((minutes % 1440) / 60);
    const parts = [
      days && t("lobby.days", { value: days }),
      hours && t("lobby.hours", { value: hours }),
      // With days left the minutes do not matter.
      !days && minutes % 60 && t("lobby.minutes", { value: minutes % 60 }),
    ];
    return parts.filter(Boolean).join(" ");
  }

  return (
    <View className="gap-2.5 rounded-2xl bg-ink p-4">
      <View className="flex-row items-center justify-between gap-2">
        <Text
          className={
            isFull || isFinished || isPlaying
              ? "font-body-bold text-base text-surface"
              : "font-body text-sm text-[#c9d6cf]"
          }
        >
          {isFinished
            ? t("lobby.finished")
            : isPlaying
              ? t("lobby.playing")
              : isFull
                ? t("lobby.gathered")
                : t("lobby.joined")}
        </Text>
        <Text className="font-heading text-[28px] leading-9 text-lime">
          {takenSeats} / {capacity}
        </Text>
      </View>
      <View className="h-2 overflow-hidden rounded-full bg-[#2b4a3c]">
        <View
          className="h-2 rounded-full bg-lime"
          style={{ width: `${Math.min(100, (takenSeats / capacity) * 100)}%` }}
        />
      </View>
      {!isFinished && !isPlaying && (
        <Text className="font-body text-sm text-[#c9d6cf]">
          {isFull ? (
            t("lobby.entryOpens", { time: bakuTime(match.entryOpensAt) })
          ) : secondsLeft === 0 ? (
            t("lobby.deadlineOver")
          ) : (
            <>
              {t("lobby.deadline", { time: deadline })} ·{" "}
              <Text className="font-body-bold text-surface">
                {t("lobby.left", { time: timeLeft() })}
              </Text>
            </>
          )}
        </Text>
      )}
    </View>
  );
}
