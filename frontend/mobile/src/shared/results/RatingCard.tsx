import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { MatchResult } from "@/shared/api/resultsApi";
import { formatRating } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Icon } from "@/shared/ui/Icon";

// What the match did with the rating of this player.
export function RatingCard({ result }: { result: MatchResult }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { ratingChange: change, ratingAt, status, serverTime, me, source } = result;
  const isFinal = status === "Final";
  const hasNumbers = !!change && change.before !== null && change.after !== null;
  const delta = change?.delta ?? 0;

  function hint() {
    if (!isFinal) {
      // Without sides there is no result, only a penalty can come.
      if (!result.sides) return undefined;
      return ratingAt && Date.parse(ratingAt) > Date.parse(serverTime)
        ? t("result.ratingAt", { time: dayLabel(ratingAt) })
        : t("result.ratingLater");
    }
    if (change && change.kind !== "Match") return t(`result.penalties.${change.kind}`);
    if (change?.isNew) return t("result.newPlayer");
    if (change || source === "NoResult") return undefined;
    return t(me.hasEntered ? "result.sameRatingHint" : "result.notEntered");
  }

  const text = hint();

  return (
    <View className="flex-row items-center gap-3 rounded-2xl border border-border bg-surface px-4 py-3.5">
      <View className="h-11 w-11 items-center justify-center rounded-xl bg-brand-soft">
        <Icon name="chart" color="#187a41" />
      </View>
      <View className="flex-1">
        <Text className="font-body text-sm text-text-secondary">{t("result.myRating")}</Text>
        {hasNumbers ? (
          <View className="flex-row flex-wrap items-center gap-x-2">
            <Text className="font-heading text-2xl leading-8 text-ink">
              {formatRating(change.before!)}
            </Text>
            <Text className="font-body text-base text-text-secondary">→</Text>
            <Text
              className={`font-heading text-2xl leading-8 ${delta < 0 ? "text-danger" : delta > 0 ? "text-brand" : "text-ink"}`}
            >
              {formatRating(change.after!)}
            </Text>
          </View>
        ) : (
          <Text className="font-body-bold text-base text-ink">
            {t(
              !isFinal ? "result.waiting" : change?.isNew ? "home.newPlayer" : "result.sameRating",
            )}
          </Text>
        )}
        {text && <Text className="font-body text-sm text-text-secondary">{text}</Text>}
      </View>
      {hasNumbers && (
        <View
          className={`h-[26px] justify-center rounded-lg px-2.5 ${delta < 0 ? "bg-danger-soft" : "bg-brand-soft"}`}
        >
          <Text
            className={`font-body-bold text-xs ${delta < 0 ? "text-danger" : "text-brand-pressed"}`}
          >
            {delta < 0 ? `−${-delta}` : `+${delta}`}
          </Text>
        </View>
      )}
    </View>
  );
}
