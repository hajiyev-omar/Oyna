import { router, useLocalSearchParams } from "expo-router";
import { useTranslation } from "react-i18next";
import { View } from "react-native";
import { useGetResultQuery, type MatchResult } from "@/shared/api/resultsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { DisputeLinks } from "@/shared/results/DisputeLinks";
import { QuestionCard } from "@/shared/results/QuestionCard";
import { RatingCard } from "@/shared/results/RatingCard";
import { ScoreCard } from "@/shared/results/ScoreCard";
import { useScoreText } from "@/shared/results/useScoreText";
import { useMatchTitle } from "@/shared/results/useMatchTitle";
import { Button } from "@/shared/ui/Button";
import { InfoRow } from "@/shared/ui/InfoRow";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function ResultScreen() {
  const { t } = useTranslation();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const userId = user?.id ?? "";
  const { data, error, refetch } = useGetResultQuery(
    { matchId: id, userId },
    // The other side can send its score at any moment.
    { skip: !user, refetchOnMountOrArgChange: true, pollingInterval: 20_000 },
  );
  const scoreText = useScoreText();
  const subtitle = useMatchTitle(id, userId);

  if (!data) return <LoadState error={error} onRetry={refetch} />;

  const { sentScore, canSendScore } = data.me;
  const cameAll = data.enteredCount >= data.seatCount;

  return (
    <Screen
      footer={
        canSendScore ? (
          <Button
            title={t("score.title")}
            onPress={() => router.push({ pathname: "/matches/[id]/score", params: { id } })}
          />
        ) : undefined
      }
    >
      <ScreenHeader title={t("result.title")} subtitle={subtitle} />
      <View className="gap-3">
        <ScoreCard result={data} />
        <Waiting result={data} />
        {data.questions.map((question) => (
          <QuestionCard key={question.disputeId} question={question} />
        ))}
        <RatingCard result={data} />
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          {!data.score && sentScore && (
            <InfoRow title={t("result.myScore")} value={scoreText(sentScore)} />
          )}
          <InfoRow
            title={t(cameAll ? "result.allCame" : "result.came")}
            value={`${data.enteredCount} / ${data.seatCount}${cameAll ? " ✓" : ""}`}
            isLast
          />
        </View>
        <DisputeLinks result={data} />
        <Button
          variant="text"
          title={t("result.players")}
          onPress={() => router.push({ pathname: "/matches/[id]", params: { id } })}
        />
      </View>
    </Screen>
  );
}

// Whom the result waits for, and until when.
function Waiting({ result }: { result: MatchResult }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { status, sides, me, answerUntil, noResultAt } = result;
  if (!sides) return <Note tone="neutral">{t("result.noSidesHint")}</Note>;

  if (status === "Disputed") return <Note tone="neutral">{t("result.disputedHint")}</Note>;

  if (status === "AwaitingScores") {
    const names = [sides.a.scorer?.name, sides.b.scorer?.name].filter(Boolean).join(", ");
    return (
      <Note tone="info">
        {names ? t("result.scorers", { names }) : t("result.nobodyCame")}{" "}
        {t("result.until", { time: dayLabel(noResultAt) })}
      </Note>
    );
  }

  if (status === "OneSubmitted" && answerUntil) {
    const silent = sides.a.hasSent ? sides.b : sides.a;
    const time = dayLabel(answerUntil);
    if (me.canSendScore) return <Note tone="info">{t("result.yourTurn", { time })}</Note>;
    return (
      <Note tone="info">
        {silent.scorer
          ? t("result.waitsFor", { name: silent.scorer.name, time })
          : t("result.waitsForNobody", { time })}
      </Note>
    );
  }
  return null;
}
