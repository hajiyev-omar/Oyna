import { router, useLocalSearchParams } from "expo-router";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useGetDisputeQuery, useGetResultQuery } from "@/shared/api/resultsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { DisputeSteps } from "@/shared/results/DisputeSteps";
import { DisputeSubject } from "@/shared/results/DisputeSubject";
import { RatingCard } from "@/shared/results/RatingCard";
import { useMatchTitle } from "@/shared/results/useMatchTitle";
import { Button } from "@/shared/ui/Button";
import { LoadState } from "@/shared/ui/LoadState";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

// M-26d
export default function DisputeScreen() {
  const { t } = useTranslation();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const userId = user?.id ?? "";
  const { data, error, refetch } = useGetDisputeQuery(
    { id, userId },
    // There are no notifications, so the decision is seen only by asking again.
    { skip: !user, refetchOnMountOrArgChange: true, pollingInterval: 20_000 },
  );
  const matchId = data?.matchId ?? "";
  const { data: result } = useGetResultQuery(
    { matchId, userId },
    { skip: !data, refetchOnMountOrArgChange: true, pollingInterval: 20_000 },
  );
  const title = useMatchTitle(matchId, data ? userId : "");

  if (!data) return <LoadState error={error} onRetry={refetch} />;

  const { decision, text, files } = data;

  return (
    <Screen
      footer={
        !decision && !text ? (
          <WriteButton id={id} title={t("dispute.write")} />
        ) : (
          <Button
            title={t("dispute.myGames")}
            onPress={() => router.dismissTo({ pathname: "/games", params: { mode: "mine" } })}
          />
        )
      }
    >
      <ScreenHeader
        title={t("dispute.view")}
        subtitle={[`D-${data.number}`, title].filter(Boolean).join(" · ")}
      />
      <View className="gap-3">
        <DisputeSubject dispute={data} userId={userId} />
        <DisputeSteps dispute={data} result={result} />
        {decision && (
          <View className="gap-1.5 rounded-2xl border border-border bg-surface px-4 py-3.5">
            <Text className="font-body text-sm text-text-secondary">{t("dispute.reason")}</Text>
            <Text className="font-body text-sm text-ink">{decision.reason}</Text>
          </View>
        )}
        {decision && result && <RatingCard result={result} />}
        <View className="gap-1.5 rounded-2xl border border-border bg-surface px-4 py-3.5">
          <Text className="font-body text-sm text-text-secondary">{t("dispute.myText")}</Text>
          <Text className="font-body text-sm text-ink">{text ?? t("dispute.noText")}</Text>
          {files.length > 0 && (
            <Text className="font-body text-sm text-text-secondary">
              {t("dispute.files", { value: files.length })}
            </Text>
          )}
        </View>
        {!decision && !!text && <WriteButton variant="text" id={id} title={t("dispute.change")} />}
      </View>
    </Screen>
  );
}

function WriteButton({ id, title, variant }: { id: string; title: string; variant?: "text" }) {
  return (
    <Button
      variant={variant}
      title={title}
      onPress={() => router.push({ pathname: "/disputes/[id]/statement", params: { id } })}
    />
  );
}
