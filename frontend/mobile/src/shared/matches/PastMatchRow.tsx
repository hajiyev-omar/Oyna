import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { PastMatchCard } from "@/shared/api/matchesApi";
import { useDayLabel } from "@/shared/lib/useDayLabel";

const outcomes = {
  Win: { box: "bg-brand-soft", text: "text-brand-pressed" },
  Draw: { box: "bg-surface-muted", text: "text-text-secondary" },
  Loss: { box: "bg-danger-soft", text: "text-danger" },
};

interface Props {
  match: PastMatchCard;
  isFirst: boolean;
  isLast: boolean;
  onPress: () => void;
}

export function PastMatchRow({ match, isFirst, isLast, onPress }: Props) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { result } = match;

  function title() {
    if (!result) return t("games.results.Cancelled");
    if (result.scoreA !== null && result.scoreB !== null) {
      return `${t("split.sideA")} ${result.scoreA} : ${result.scoreB} ${t("split.sideB")}`;
    }
    if (result.source === "NoResult") return t("games.results.NoResult");
    return t(result.status === "Disputed" ? "games.results.Disputed" : "games.results.Waiting");
  }

  const outcome = result?.outcome;
  const { box, text } = outcomes[outcome ?? "Draw"];
  const change = result?.ratingChange;

  return (
    <Pressable
      accessibilityRole="button"
      onPress={onPress}
      className={`border-x border-border bg-surface px-4 active:opacity-80 ${isFirst ? "rounded-t-2xl border-t pt-1" : ""} ${isLast ? "rounded-b-2xl border-b pb-1" : ""}`}
    >
      <View
        className={`flex-row items-center gap-3 py-2.5 ${isLast ? "" : "border-b border-surface-muted"}`}
      >
        <View className={`h-7 w-7 items-center justify-center rounded-lg ${box}`}>
          <Text className={`font-body-bold text-xs ${text}`}>
            {outcome ? t(`games.outcomes.${outcome}`) : "–"}
          </Text>
        </View>
        <View className="flex-1">
          <Text className="font-body-bold text-base text-ink">{title()}</Text>
          <Text className="font-body text-sm text-text-secondary">
            {dayLabel(match.startsAt)} · {match.field.complexName}
          </Text>
        </View>
        {match.actionNeeded && (
          <View className="h-9 justify-center rounded-xl bg-ink px-3">
            <Text className="font-body-bold text-sm text-lime">
              {t(`games.actions.${match.actionNeeded}`)}
            </Text>
          </View>
        )}
        {!!change && (
          <Text
            className={`font-body-bold text-sm ${change > 0 ? "text-brand-pressed" : "text-danger"}`}
          >
            {change > 0 ? `+${change}` : `−${-change}`}
          </Text>
        )}
      </View>
    </Pressable>
  );
}
