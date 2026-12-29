import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { Game } from "@/shared/api/championshipsApi";
import { bakuDay, bakuTime, dayName } from "@/shared/lib/format";
import { useChampionshipText } from "./useChampionshipText";

// Games by days. The ones without a time are at the end.
export function Schedule({ games, isLeague }: { games: Game[]; isLeague: boolean }) {
  const { t } = useTranslation();
  const text = useChampionshipText();

  const days = new Map<string, Game[]>();
  const sorted = [...games].sort((a, b) =>
    (a.slot?.startsAt ?? "9").localeCompare(b.slot?.startsAt ?? "9"),
  );
  for (const game of sorted) {
    const day = game.slot ? bakuDay(game.slot.startsAt) : "";
    days.set(day, [...(days.get(day) ?? []), game]);
  }

  return [...days].map(([day, items]) => (
    <View key={day} className="gap-3">
      <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
        {day ? `${t(`days.${dayName(day)}`)}, ${text.day(day)}` : t("championships.noTime")}
      </Text>
      <View className="rounded-2xl border border-border bg-surface px-4 py-1">
        {items.map((game, index) => (
          <GameRow
            key={game.id}
            game={game}
            isLeague={isLeague}
            isLast={index === items.length - 1}
          />
        ))}
      </View>
    </View>
  ));
}

interface GameRowProps {
  game: Game;
  isLeague: boolean;
  isLast: boolean;
}

export function GameRow({ game, isLeague, isLast }: GameRowProps) {
  const { t } = useTranslation();
  const text = useChampionshipText();
  const { teamA, teamB, slot, result, isLive } = game;
  const details = [text.stage(game, isLeague)];
  if (slot) details.push(`${slot.complexName} · ${slot.fieldName}`);
  if (result?.kind === "Technical") details.push(t("championships.technical"));

  return (
    <View
      className={`flex-row items-center gap-3 py-2.5 ${isLast ? "" : "border-b border-surface-muted"}`}
    >
      <Text className="w-11 font-body-bold text-sm text-ink">
        {slot ? bakuTime(slot.startsAt) : "—"}
      </Text>
      <View className="flex-1">
        <Text className="font-body-bold text-base text-ink">
          {teamA?.name ?? "?"} — {teamB?.name ?? "?"}
        </Text>
        <Text className="font-body text-sm text-text-secondary">{details.join(" · ")}</Text>
      </View>
      {result ? (
        <View className="items-end">
          <Text className="font-heading text-lg leading-7 text-ink">
            {result.scoreA} : {result.scoreB}
          </Text>
          {result.penaltiesA !== null && (
            <Text className="font-body text-xs text-text-secondary">
              {t("championships.penalties", { a: result.penaltiesA, b: result.penaltiesB })}
            </Text>
          )}
        </View>
      ) : (
        isLive && (
          <View className="h-[26px] justify-center rounded-lg bg-brand-soft px-2.5">
            <Text className="font-body-bold text-xs text-brand-pressed">
              {t("championships.live")}
            </Text>
          </View>
        )
      )}
    </View>
  );
}
