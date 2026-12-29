import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useAnswerQuestionMutation, type Answer, type Question } from "@/shared/api/resultsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Button } from "@/shared/ui/Button";
import { useScoreText } from "./useScoreText";

export function QuestionCard({ question }: { question: Question }) {
  const { t } = useTranslation();
  const scoreText = useScoreText();
  const [sendAnswer, { isLoading, error }] = useAnswerQuestionMutation();
  const [answer, setAnswer] = useState<Answer>();
  const { kind, scoreA, scoreB, player } = question;

  const options: Answer[] =
    kind === "Score" ? ["ScoreA", "ScoreB", "DontKnow"] : ["SamePerson", "OtherPerson", "DontKnow"];

  function label(value: Answer) {
    if (value === "ScoreA") return scoreText(scoreA);
    if (value === "ScoreB") return scoreText(scoreB);
    return t(`question.${value}`);
  }

  return (
    <View className="gap-2.5 rounded-2xl border border-border bg-surface px-4 py-3.5">
      <Text className="font-body text-sm text-text-secondary">{t("question.title")}</Text>
      <Text className="font-body-bold text-base text-ink">
        {kind === "Score" ? t("question.score") : t("question.person", { name: player?.name })}
      </Text>
      {question.answer ? (
        <Text className="font-body text-sm text-text-secondary">
          {t("question.answered", { answer: label(question.answer) })}
        </Text>
      ) : (
        <>
          {options.map((option) => (
            <Pressable
              key={option}
              accessibilityRole="radio"
              accessibilityState={{ checked: option === answer }}
              onPress={() => setAnswer(option)}
              className={`min-h-11 justify-center rounded-xl border-2 px-3.5 py-2 ${option === answer ? "border-brand bg-brand-soft" : "border-border"}`}
            >
              <Text className="font-body-bold text-sm text-ink">{label(option)}</Text>
            </Pressable>
          ))}
          <ErrorText error={error} />
          <Button
            title={t("question.send")}
            disabled={!answer || isLoading}
            onPress={() => answer && sendAnswer({ disputeId: question.disputeId, answer })}
          />
          <Text className="font-body text-xs text-text-secondary">{t("question.once")}</Text>
        </>
      )}
    </View>
  );
}
