import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { MatchResult } from "@/shared/api/resultsApi";

export function ScoreCard({ result }: { result: MatchResult }) {
  const { t } = useTranslation();
  const { score, source, status, sides } = result;

  const badge = !sides
    ? "result.noSides"
    : source
      ? `result.sources.${source}`
      : `result.statuses.${status}`;

  return (
    <View className="gap-2.5 rounded-2xl bg-ink px-4 py-[18px]">
      <View className="flex-row items-center">
        <Side title={t("split.sideA")} goals={score?.scoreA} other={score?.scoreB} />
        <Text className="font-heading text-[40px] leading-[64px] text-[#c9d6cf]">:</Text>
        <Side title={t("split.sideB")} goals={score?.scoreB} other={score?.scoreA} />
      </View>
      <View className="min-h-[26px] justify-center self-center rounded-lg bg-lime px-2.5 py-1">
        <Text className="text-center font-body-bold text-xs text-ink">{t(badge)}</Text>
      </View>
    </View>
  );
}

function Side({ title, goals, other }: { title: string; goals?: number; other?: number }) {
  const isWinner = goals !== undefined && other !== undefined && goals > other;
  return (
    <View className="flex-1 items-center">
      <Text className="font-body text-sm text-[#c9d6cf]">{title}</Text>
      <Text
        className={`font-heading text-[56px] leading-[72px] ${isWinner ? "text-lime" : "text-surface"}`}
      >
        {goals ?? "–"}
      </Text>
    </View>
  );
}
