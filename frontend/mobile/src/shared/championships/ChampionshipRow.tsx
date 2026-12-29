import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { ChampionshipCard } from "@/shared/api/championshipsApi";
import { formatRating } from "@/shared/lib/format";
import { Icon } from "@/shared/ui/Icon";
import { useChampionshipText } from "./useChampionshipText";

// The first one of the active list is dark.
export function ChampionshipRow({ item, isDark }: { item: ChampionshipCard; isDark: boolean }) {
  const { t } = useTranslation();
  const text = useChampionshipText();
  const { first, second, third } = item.prizesMinor;
  const prizes = ((first ?? 0) + (second ?? 0) + (third ?? 0)) / 100;
  const isOver = item.status === "Finished" || item.status === "Cancelled";
  const hasGames = item.status === "Running" || item.status === "Finished";

  const details = [`${item.format.replace("x", "×")} · ${text.dates(item)}`];
  if (item.winner) {
    details.push(
      [
        t("championships.winnerIs", { name: item.winner.name }),
        ...(item.third ? [t("championships.thirdIs", { name: item.third.name })] : []),
      ].join(" · "),
    );
  }

  const badge = isDark
    ? { box: "bg-lime", text: "text-ink" }
    : item.isOpen
      ? { box: "bg-warning-soft", text: "text-warning-text" }
      : item.status === "Running"
        ? { box: "bg-brand-soft", text: "text-brand-pressed" }
        : { box: "bg-surface-muted", text: "text-text-secondary" };

  return (
    <Pressable
      accessibilityRole="button"
      onPress={() =>
        router.push({
          pathname: hasGames ? "/championships/[id]/games" : "/championships/[id]",
          params: { id: item.id },
        })
      }
      className={`gap-2.5 rounded-2xl p-4 active:opacity-80 ${isDark ? "bg-ink" : "border border-border bg-surface"}`}
    >
      <View className={`h-[26px] justify-center self-start rounded-lg px-2.5 ${badge.box}`}>
        <Text className={`font-body-bold text-xs ${badge.text}`}>{text.status(item)}</Text>
      </View>
      <View className="gap-0.5">
        <Text
          className={`font-body-bold text-lg leading-6 ${isDark ? "text-surface" : "text-ink"}`}
        >
          {text.name(item)}
        </Text>
        {details.map((line) => (
          <Text
            key={line}
            className={`font-body text-sm ${isDark ? "text-on-night" : "text-text-secondary"}`}
          >
            {line}
          </Text>
        ))}
      </View>
      <View className="flex-row items-center gap-1.5">
        {prizes > 0 && (
          <>
            <Icon name="trophy" size={18} color={isDark ? "#b8e94a" : "#187a41"} />
            <Text className={`font-body-bold text-sm ${isDark ? "text-surface" : "text-ink"}`}>
              {t("championships.fund", { value: formatRating(prizes) })}
            </Text>
          </>
        )}
        <Text
          className={`flex-1 text-right font-body text-sm ${isDark ? "text-on-night" : "text-text-secondary"}`}
        >
          {t("championships.teamCount", {
            value: isOver ? item.teams : `${item.teams} / ${item.places}`,
          })}
        </Text>
      </View>
    </Pressable>
  );
}
