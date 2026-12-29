import { router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useGetMatchQuery, useHandOverMutation, type Match } from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatRating } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { useLeaveTerms } from "@/shared/matches/useLeaveTerms";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { RadioCard } from "@/shared/ui/RadioCard";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function HandOverScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const { data, error, refetch, fulfilledTimeStamp } = useGetMatchQuery(
    { id, userId: user?.id ?? "" },
    { skip: !user, pollingInterval: 20_000 },
  );

  if (!data || !user) return <LoadState error={error} onRetry={refetch} />;
  const clockShift = (fulfilledTimeStamp ?? 0) - Date.parse(data.serverTime);
  return <HandOver match={data} userId={user.id} clockShift={clockShift} />;
}

interface Props {
  match: Match;
  userId: string;
  clockShift: number;
}

function HandOver({ match, userId, clockShift }: Props) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { isFree } = useLeaveTerms(match, userId, clockShift);
  const [selectedId, setSelectedId] = useState<string>();
  const [isLeaving, setIsLeaving] = useState(true);
  const [handOver, { isLoading, isSuccess, error }] = useHandOverMutation();

  const others = match.players.filter((player) => !player.isCaptain);
  // The chosen player may have left in the meantime.
  const selected = others.find((player) => player.id === selectedId);

  async function submit(playerId: string) {
    const { error } = await handOver({ matchId: match.id, playerId, leave: isLeaving });
    if (error) return;
    if (isLeaving) router.dismissTo({ pathname: "/games", params: { mode: "mine" } });
    else router.dismissTo({ pathname: "/matches/[id]", params: { id: match.id } });
  }

  return (
    <Screen
      footer={
        <>
          <ErrorText error={error} />
          <Button
            title={t(isLeaving ? "handOver.confirmAndLeave" : "handOver.title")}
            disabled={!selected || isLoading || isSuccess}
            onPress={() => selected && submit(selected.id)}
          />
          <Button
            variant="text"
            title={t("cancelMatch.title")}
            onPress={() =>
              router.push({ pathname: "/matches/[id]/cancel", params: { id: match.id } })
            }
          />
        </>
      }
    >
      <ScreenHeader
        title={t("handOver.title")}
        subtitle={`${dayLabel(match.startsAt)} · ${match.field.complexName} · ${match.field.name}`}
      />
      <View className="gap-3.5">
        <Note tone="info">{t("handOver.note")}</Note>
        <View accessibilityRole="radiogroup" className="gap-2">
          <Text className="font-body-bold text-sm text-ink">{t("handOver.newCaptain")}</Text>
          {others.map((player) => (
            <RadioCard
              key={player.id}
              title={player.name}
              text={`${t(`profile.positions.${player.position}`)} · ${player.rating === null ? t("home.newPlayer") : formatRating(player.rating)}`}
              selected={player.id === selected?.id}
              onPress={() => setSelectedId(player.id)}
            />
          ))}
          {others.length === 0 && (
            <Text className="font-body text-sm text-text-secondary">{t("handOver.nobody")}</Text>
          )}
        </View>
        {selected && match.split?.sideB.playerIds.includes(selected.id) && (
          <Note tone="warning">{t("handOver.splitGoes")}</Note>
        )}
        <Pressable
          accessibilityRole="checkbox"
          accessibilityState={{ checked: isLeaving }}
          onPress={() => setIsLeaving(!isLeaving)}
          className="min-h-11 flex-row items-center gap-3 active:opacity-80"
        >
          <View
            className={`h-[22px] w-[22px] items-center justify-center rounded ${isLeaving ? "bg-brand" : "border border-input-strong"}`}
          >
            {isLeaving && <Icon name="check" size={18} color="#ffffff" />}
          </View>
          <View className="flex-1">
            <Text className="font-body text-base text-ink">{t("handOver.leave")}</Text>
            <Text className="font-body text-xs text-text-secondary">
              {t(isFree ? "handOver.leaveFree" : "handOver.leaveLate")}
            </Text>
          </View>
        </Pressable>
      </View>
    </Screen>
  );
}
