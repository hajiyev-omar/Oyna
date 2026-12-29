import { useLocalSearchParams } from "expo-router";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import {
  useAnswerRequestMutation,
  useGetMatchQuery,
  useGetRequestsQuery,
  type JoinRequest,
} from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PlayerLink } from "@/shared/friends/PlayerLink";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function RequestsScreen() {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const match = useGetMatchQuery({ id, userId: user?.id ?? "" }, { skip: !user });
  const requests = useGetRequestsQuery(id, {
    skip: !user,
    refetchOnMountOrArgChange: true,
    pollingInterval: 20_000,
  });

  if (!match.data || !requests.data) {
    return (
      <LoadState
        error={match.error ?? requests.error}
        onRetry={() => {
          match.refetch();
          requests.refetch();
        }}
      />
    );
  }

  const { items, freeSeats } = requests.data;
  const subtitle = [
    dayLabel(match.data.startsAt),
    freeSeats > 0 ? t("lobby.freeSeats", { value: freeSeats }) : t("lobby.gathered"),
  ];
  if (items.length > 0) subtitle.push(t("requests.count", { value: items.length }));

  return (
    <Screen>
      <ScreenHeader title={t("requests.title")} subtitle={subtitle.join(" · ")} />
      <View className="gap-3">
        {items.map((request) => (
          <RequestCard key={request.id} matchId={id} request={request} />
        ))}
        {items.length > 0 ? (
          <Note tone="neutral">{t("requests.note")}</Note>
        ) : (
          <Text className="py-10 text-center font-body text-base text-text-secondary">
            {t("requests.empty")}
          </Text>
        )}
      </View>
    </Screen>
  );
}

function RequestCard({ matchId, request }: { matchId: string; request: JoinRequest }) {
  const { t } = useTranslation();
  const [answer, { isLoading, isSuccess, error }] = useAnswerRequestMutation();
  // After success the card goes away together with the new list.
  const isDisabled = isLoading || isSuccess;

  return (
    <View className="gap-2 rounded-2xl border border-border bg-surface px-4 pb-3.5 pt-1">
      <PlayerLink player={request} />
      <ErrorText error={error} />
      <View className="flex-row gap-2">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("requests.decline")}: ${request.name}`}
          disabled={isDisabled}
          onPress={() => answer({ matchId, playerId: request.id, answer: "decline" })}
          className="h-11 flex-1 items-center justify-center rounded-xl border-[1.5px] border-ink bg-surface active:opacity-80 disabled:opacity-50"
        >
          <Text className="font-body-bold text-sm text-ink">{t("requests.decline")}</Text>
        </Pressable>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("requests.accept")}: ${request.name}`}
          disabled={isDisabled}
          onPress={() => answer({ matchId, playerId: request.id, answer: "accept" })}
          className="h-11 flex-1 items-center justify-center rounded-xl bg-brand active:opacity-80 disabled:opacity-50"
        >
          <Text className="font-body-bold text-sm text-white">{t("requests.accept")}</Text>
        </Pressable>
      </View>
    </View>
  );
}
