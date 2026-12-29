import { router, useLocalSearchParams } from "expo-router";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useCancelMatchMutation, useGetMatchQuery } from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { InfoRow } from "@/shared/ui/InfoRow";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function CancelMatchScreen() {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const {
    data: match,
    error,
    refetch,
  } = useGetMatchQuery(
    { id, userId: user?.id ?? "" },
    { skip: !user, refetchOnMountOrArgChange: true, pollingInterval: 20_000 },
  );
  const [cancelMatch, cancelling] = useCancelMatchMutation();

  if (!match) return <LoadState error={error} onRetry={refetch} />;
  const { canCancel } = match.me;

  async function submit() {
    const { error } = await cancelMatch(id);
    // The lobby shows that the match is cancelled.
    if (!error) router.dismissTo({ pathname: "/matches/[id]", params: { id } });
  }

  return (
    <Screen
      footer={
        <>
          <ErrorText error={cancelling.error} />
          {canCancel || cancelling.isSuccess ? (
            <Button
              variant="danger"
              title={t("cancelMatch.title")}
              disabled={cancelling.isLoading || cancelling.isSuccess}
              onPress={submit}
            />
          ) : (
            <Button
              title={t("handOver.title")}
              onPress={() =>
                router.dismissTo({ pathname: "/matches/[id]/hand-over", params: { id } })
              }
            />
          )}
          <Button variant="text" title={t("common.back")} onPress={goBack} />
        </>
      }
    >
      <ScreenHeader
        title={t("cancelMatch.title")}
        subtitle={`${dayLabel(match.startsAt)} · ${match.field.complexName} · ${match.field.name}`}
      />
      <View className="gap-3.5">
        <Note tone="danger">{t(canCancel ? "cancelMatch.warning" : "cancelMatch.tooLate")}</Note>
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <InfoRow title={t("cancelMatch.players")} value={String(match.takenSeats)} />
          <InfoRow
            title={t("cancelMatch.field")}
            value={t(canCancel ? "cancelMatch.fieldFree" : "cancelMatch.fieldStays")}
            isLast
          />
        </View>
        {canCancel && (
          <Text className="font-body text-sm text-text-secondary">{t("cancelMatch.rule")}</Text>
        )}
      </View>
    </Screen>
  );
}
