import { useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useGetMatchQuery } from "@/shared/api/matchesApi";
import { useGetResultQuery, type Score } from "@/shared/api/resultsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { Goals } from "@/shared/results/Goals";
import { StatementForm } from "@/shared/results/StatementForm";
import { useMatchTitle } from "@/shared/results/useMatchTitle";
import { useScoreText } from "@/shared/results/useScoreText";
import { InfoRow } from "@/shared/ui/InfoRow";
import { LoadState } from "@/shared/ui/LoadState";
import { Select } from "@/shared/ui/Select";

// M-26c: a new dispute about the score, or about a person who was not that player.
export default function NewDisputeScreen() {
  const { t } = useTranslation();
  const { id, kind } = useLocalSearchParams<{ id: string; kind?: "Score" | "Person" }>();
  const { user } = useAuth();
  const userId = user?.id ?? "";
  const scoreText = useScoreText();
  const subtitle = useMatchTitle(id, userId);
  const result = useGetResultQuery({ matchId: id, userId }, { skip: !user });
  const match = useGetMatchQuery({ id, userId }, { skip: !user });
  const [changed, setChanged] = useState<Score>();
  const [playerId, setPlayerId] = useState("");

  if (!result.data || !match.data) {
    return (
      <LoadState
        error={result.error ?? match.error}
        onRetry={() => {
          result.refetch();
          match.refetch();
        }}
      />
    );
  }

  if (kind === "Person") {
    const players = match.data.players.filter((player) => player.id !== userId);
    return (
      <StatementForm
        matchId={id}
        title={t("dispute.reportTitle")}
        subtitle={subtitle}
        playerId={playerId}
        isReady={!!playerId}
      >
        <View className="gap-1.5">
          <Text className="font-body-bold text-sm text-ink">{t("dispute.who")}</Text>
          <Select
            label={t("dispute.who")}
            placeholder={t("dispute.choosePlayer")}
            options={players.map((player) => player.id)}
            value={playerId}
            getLabel={(option) => players.find((player) => player.id === option)?.name ?? ""}
            onChange={setPlayerId}
          />
        </View>
      </StatementForm>
    );
  }

  const { score: accepted, me } = result.data;
  const score = changed ?? accepted ?? { scoreA: 0, scoreB: 0 };
  const isSame = score.scoreA === accepted?.scoreA && score.scoreB === accepted?.scoreB;

  return (
    <StatementForm
      matchId={id}
      title={t("dispute.title")}
      subtitle={subtitle}
      score={score}
      isReady={!isSame}
    >
      {accepted && (
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <InfoRow title={t("dispute.acceptedScore")} value={scoreText(accepted)} isLast />
        </View>
      )}
      <Text className="font-body-bold text-sm text-ink">{t("dispute.rightScore")}</Text>
      <View className="flex-row gap-2.5">
        <Goals
          title={t("split.sideA")}
          isMine={me.side === "A"}
          value={score.scoreA}
          onChange={(scoreA) => setChanged({ ...score, scoreA })}
        />
        <Goals
          isDark
          title={t("split.sideB")}
          isMine={me.side === "B"}
          value={score.scoreB}
          onChange={(scoreB) => setChanged({ ...score, scoreB })}
        />
      </View>
    </StatementForm>
  );
}
