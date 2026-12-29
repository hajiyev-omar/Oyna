import { Redirect, useLocalSearchParams } from "expo-router";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useGetDisputeQuery } from "@/shared/api/resultsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { DisputeSubject } from "@/shared/results/DisputeSubject";
import { StatementForm } from "@/shared/results/StatementForm";
import { useMatchTitle } from "@/shared/results/useMatchTitle";
import { useScoreText } from "@/shared/results/useScoreText";
import { LoadState } from "@/shared/ui/LoadState";

// M-26c for a dispute that is already open: my text and my files.
export default function StatementScreen() {
  const { t } = useTranslation();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const userId = user?.id ?? "";
  const scoreText = useScoreText();
  const { data, error, refetch } = useGetDisputeQuery({ id, userId }, { skip: !user });
  const subtitle = useMatchTitle(data?.matchId ?? "", data ? userId : "");

  if (!data) return <LoadState error={error} onRetry={refetch} />;
  if (data.decision) return <Redirect href={{ pathname: "/disputes/[id]", params: { id } }} />;

  return (
    <StatementForm
      matchId={data.matchId}
      title={t("dispute.view")}
      subtitle={subtitle}
      dispute={data}
      isReady
    >
      {data.kind === "Person" ? (
        <DisputeSubject dispute={data} userId={userId} />
      ) : (
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <View className="flex-row justify-between gap-3 border-b border-surface-muted py-3">
            <Text className="font-body text-sm text-text-secondary">{t("dispute.myScore")}</Text>
            <Text className="font-body-bold text-sm text-ink">{scoreText(data.myScore)}</Text>
          </View>
          <View className="flex-row justify-between gap-3 py-3">
            <Text className="flex-1 font-body text-sm text-text-secondary">
              {data.otherParty
                ? t("dispute.scoreOf", { name: data.otherParty.name })
                : t("dispute.otherScore")}
            </Text>
            <Text className="font-body-bold text-sm text-danger">{scoreText(data.otherScore)}</Text>
          </View>
        </View>
      )}
    </StatementForm>
  );
}
