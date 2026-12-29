import { Redirect, router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useGetResultQuery, useSendScoreMutation } from "@/shared/api/resultsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { useMatchTitle } from "@/shared/results/useMatchTitle";
import { Button } from "@/shared/ui/Button";
import { InfoRow } from "@/shared/ui/InfoRow";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

const MAX_GOALS = 99;

export default function ScoreScreen() {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const userId = user?.id ?? "";
  const { data, error, refetch } = useGetResultQuery(
    { matchId: id, userId },
    { skip: !user, refetchOnMountOrArgChange: true },
  );
  const [sendScore, sending] = useSendScoreMutation();
  const [scoreA, setScoreA] = useState(0);
  const [scoreB, setScoreB] = useState(0);
  const subtitle = useMatchTitle(id, userId);

  if (!data) return <LoadState error={error} onRetry={refetch} />;

  const { sides, me, answerUntil } = data;
  // The score is sent already, or somebody else sends it. After an error the text of the error stays.
  if (!sides || (!me.canSendScore && !sending.isLoading && !sending.error)) {
    return <Redirect href={{ pathname: "/matches/[id]/result", params: { id } }} />;
  }

  const other = me.side === "A" ? sides.b : sides.a;
  const person = (side: typeof other) =>
    side.scorer
      ? side.scorer.id === userId
        ? t("score.you", { name: side.scorer.name })
        : side.scorer.name
      : "–";
  // The captain did not come, so another player of the side sends the score.
  const role = (side: typeof other, name: "A" | "B") =>
    t(
      side.scorer && side.scorer.id !== side.captain?.id
        ? `score.scorer${name}`
        : `split.captain${name}`,
    );

  async function send() {
    const { data: saved } = await sendScore({ matchId: id, scoreA, scoreB });
    if (saved) router.replace({ pathname: "/matches/[id]/result", params: { id } });
  }

  return (
    <Screen
      footer={
        <Button
          title={t("score.send")}
          disabled={sending.isLoading || !me.canSendScore}
          onPress={send}
        />
      }
    >
      <ScreenHeader title={t("score.title")} subtitle={subtitle} />
      <View className="gap-3">
        <View className="flex-row gap-2.5">
          <Goals
            title={t("split.sideA")}
            isMine={me.side === "A"}
            value={scoreA}
            onChange={setScoreA}
          />
          <Goals
            isDark
            title={t("split.sideB")}
            isMine={me.side === "B"}
            value={scoreB}
            onChange={setScoreB}
          />
        </View>
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <InfoRow title={role(sides.a, "A")} value={person(sides.a)} />
          <InfoRow title={role(sides.b, "B")} value={person(sides.b)} isLast />
        </View>
        <ErrorText error={sending.error} />
        <Note tone="info">
          {other.hasSent
            ? t("score.otherSent")
            : other.scorer
              ? t("score.otherToo", { name: other.scorer.name })
              : t("score.otherNobody")}
        </Note>
        <Text className="font-body text-xs text-text-secondary">
          {other.hasSent && answerUntil
            ? t("score.answerUntil", { time: dayLabel(answerUntil) })
            : t("score.timeout")}{" "}
          {t("score.once")}
        </Text>
      </View>
    </Screen>
  );
}

interface GoalsProps {
  title: string;
  isMine: boolean;
  isDark?: boolean;
  value: number;
  onChange: (value: number) => void;
}

function Goals({ title, isMine, isDark, value, onChange }: GoalsProps) {
  const { t } = useTranslation();
  const button = `h-11 w-11 items-center justify-center rounded-full active:opacity-80 disabled:opacity-40 ${isDark ? "bg-[#2b4a3c]" : "bg-surface-muted"}`;
  const sign = `font-body-bold text-[22px] leading-7 ${isDark ? "text-surface" : "text-ink"}`;

  return (
    <View
      className={`flex-1 items-center gap-2 rounded-2xl px-2 py-4 ${isDark ? "border border-ink bg-ink" : "border border-border bg-surface"}`}
    >
      <Text className={`font-body text-sm ${isDark ? "text-[#c9d6cf]" : "text-text-secondary"}`}>
        {isMine ? t("score.mySide", { side: title }) : title}
      </Text>
      <Text
        accessibilityLiveRegion="polite"
        className={`font-heading text-[56px] leading-[72px] ${isDark ? "text-lime" : "text-ink"}`}
      >
        {value}
      </Text>
      <View className="flex-row gap-3">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("score.less", { side: title })}
          disabled={value === 0}
          onPress={() => onChange(value - 1)}
          className={button}
        >
          <Text className={sign}>−</Text>
        </Pressable>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("score.more", { side: title })}
          disabled={value === MAX_GOALS}
          onPress={() => onChange(value + 1)}
          className={button}
        >
          <Text className={sign}>+</Text>
        </Pressable>
      </View>
    </View>
  );
}
