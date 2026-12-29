import { Redirect, router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useGetResultQuery, useSendScoreMutation } from "@/shared/api/resultsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Goals } from "@/shared/results/Goals";
import { useMatchTitle } from "@/shared/results/useMatchTitle";
import { Button } from "@/shared/ui/Button";
import { InfoRow } from "@/shared/ui/InfoRow";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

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
