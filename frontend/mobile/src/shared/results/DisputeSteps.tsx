import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { Dispute, MatchResult } from "@/shared/api/resultsApi";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Icon } from "@/shared/ui/Icon";
import { useScoreText } from "./useScoreText";

interface Props {
  dispute: Dispute;
  result?: MatchResult;
}

// Opened → the moderator looks → the decision.
export function DisputeSteps({ dispute, result }: Props) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const scoreText = useScoreText();
  const { answers, decision, dueAt, kind, myScore, otherScore, openedByMe, otherParty } = dispute;
  // ScoreA is always the score of side A.
  const isSideA = result?.me.side === "A";

  function votes() {
    if (!answers) return undefined;
    const lines =
      kind === "Score"
        ? ([
            ["forMe", isSideA ? answers.scoreA : answers.scoreB],
            ["forOther", isSideA ? answers.scoreB : answers.scoreA],
          ] as const)
        : ([
            ["same", answers.samePerson],
            ["other", answers.otherPerson],
          ] as const);
    return [...lines, ["dontKnow", answers.dontKnow], ["notAnswered", answers.notAnswered]]
      .map(([key, value]) => t(`dispute.${key}`, { value }))
      .join(" · ");
  }

  function decisionText() {
    if (decision?.decision === "NoResult") return t("dispute.noResult");
    if (decision?.decision === "Rejected") return t("dispute.rejected");
    return scoreText((decision?.decision === "ScoreA") === isSideA ? myScore : otherScore);
  }

  const isLate = !!result && Date.parse(result.serverTime) > Date.parse(dueAt);
  const opener = openedByMe ? t("dispute.you") : (otherParty?.name ?? t("dispute.otherSide"));

  return (
    <View className="rounded-2xl border border-border bg-surface px-4 pb-0.5 pt-4">
      <Step isDone title={t("dispute.opened")} text={`${dayLabel(dispute.openedAt)} · ${opener}`} />
      <Step
        isDone={!!answers || !!decision}
        title={t(answers ? "dispute.asked" : decision ? "dispute.looked" : "dispute.looking")}
        // Without the result it is not known which votes are for whom.
        text={kind === "Score" && !result ? undefined : votes()}
      />
      {decision ? (
        <Step
          isDone
          isLast
          title={
            decision.decision.startsWith("Score") && !result
              ? t("dispute.decided")
              : t("dispute.decision", { text: decisionText() })
          }
          text={`${dayLabel(decision.at)} · ${t("dispute.moderator")}`}
        />
      ) : (
        <Step
          isLast
          title={t("dispute.waiting")}
          text={isLate ? t("dispute.late") : t("dispute.due", { time: dayLabel(dueAt) })}
        />
      )}
    </View>
  );
}

interface StepProps {
  title: string;
  text?: string;
  isDone?: boolean;
  isLast?: boolean;
}

function Step({ title, text, isDone, isLast }: StepProps) {
  return (
    <View className="flex-row gap-3">
      <View className="items-center">
        <View
          className={`h-6 w-6 items-center justify-center rounded-full ${isDone ? "bg-brand" : "border-2 border-input-strong"}`}
        >
          {isDone && <Icon name="check" size={14} color="#ffffff" />}
        </View>
        {!isLast && (
          <View className={`min-h-[18px] w-0.5 flex-1 ${isDone ? "bg-brand" : "bg-border"}`} />
        )}
      </View>
      <View className="flex-1 pb-3.5">
        <Text className="font-body-bold text-base text-ink">{title}</Text>
        {text && <Text className="font-body text-sm text-text-secondary">{text}</Text>}
      </View>
    </View>
  );
}
