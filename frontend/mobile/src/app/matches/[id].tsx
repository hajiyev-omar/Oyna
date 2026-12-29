import { router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, ScrollView, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useGetMatchQuery, type Match } from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { bakuDay, bakuTime, dayName, formatDay } from "@/shared/lib/format";
import { CaptainMenu } from "@/shared/matches/CaptainMenu";
import { GatheringCard } from "@/shared/matches/GatheringCard";
import { MatchCancelled } from "@/shared/matches/MatchCancelled";
import { PlayerRow } from "@/shared/matches/PlayerRow";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

// So many players are shown before the list is opened.
const SHORT_LIST = 4;

export default function MatchScreen() {
  const { t } = useTranslation();
  const { top, bottom } = useSafeAreaInsets();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const [isMenuOpen, setIsMenuOpen] = useState(false);
  const { data, currentData, error, isError, refetch, fulfilledTimeStamp } = useGetMatchQuery(
    { id, userId: user?.id ?? "" },
    // There are no notifications yet, so new players are seen only by asking again.
    { skip: !user, refetchOnMountOrArgChange: true, pollingInterval: 20_000 },
  );

  // Without internet the last known state stays. A match that is closed for the player does not.
  const isGone = isError && error && "status" in error && error.status === 404;
  const match = isGone ? undefined : (currentData ?? data);
  if (!match) return <LoadState error={error} onRetry={refetch} />;

  const day = bakuDay(match.startsAt);
  const field = `${match.field.complexName} · ${match.field.name}`;
  const time = `${formatDay(day)} · ${bakuTime(match.startsAt)}`;

  if (match.status === "Cancelled") {
    return (
      <MatchCancelled match={match} place={`${t(`days.${dayName(day)}`)}, ${time}\n${field}`} />
    );
  }

  const clockShift = (fulfilledTimeStamp ?? 0) - Date.parse(match.serverTime);
  const isStarted = Date.parse(match.serverTime) >= Date.parse(match.startsAt);
  const isMember = match.players.some((player) => player.id === user?.id);
  const canInvite =
    isMember && match.status === "Active" && !isStarted && match.takenSeats < match.capacity;
  const canManage = match.me.isCaptain && match.status === "Active" && !isStarted;

  return (
    <View className="flex-1 bg-background">
      <ScrollView
        contentContainerStyle={{
          paddingTop: top + 16,
          paddingHorizontal: 20,
          paddingBottom: bottom + 16,
        }}
      >
        <ScreenHeader
          title={t("lobby.title")}
          subtitle={`${t(`shortDays.${dayName(day)}`)}, ${time} · ${field}`}
        >
          {canManage && (
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={t("lobby.more")}
              onPress={() => setIsMenuOpen(true)}
              className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
            >
              <Icon name="more" />
            </Pressable>
          )}
        </ScreenHeader>

        <View className="gap-3.5">
          <GatheringCard match={match} clockShift={clockShift} />
          {canInvite && (
            <>
              <View className="rounded-2xl bg-warning-soft px-4 py-3.5">
                <Text className="font-body text-sm text-warning-text">
                  <Text className="font-body-bold">
                    {t("lobby.missing", { value: match.capacity - match.takenSeats })}
                  </Text>{" "}
                  · {t("lobby.inviteFriends")}
                </Text>
              </View>
              <Button
                variant="outline"
                icon="invite"
                title={t("invite.title")}
                onPress={() =>
                  router.push({ pathname: "/matches/[id]/invite", params: { id: match.id } })
                }
              />
            </>
          )}
          <Players match={match} isStarted={isStarted} />
        </View>
      </ScrollView>

      {isMenuOpen && canManage && (
        <CaptainMenu match={match} onClose={() => setIsMenuOpen(false)} />
      )}
    </View>
  );
}

function Players({ match, isStarted }: { match: Match; isStarted: boolean }) {
  const { t } = useTranslation();
  const [isAll, setIsAll] = useState(false);

  const players = isAll ? match.players : match.players.slice(0, SHORT_LIST);
  const freeSeats = isStarted ? 0 : match.capacity - match.takenSeats;

  return (
    <>
      <View className="rounded-2xl border border-border bg-surface px-4 py-1">
        {players.map((player, index) => (
          <View
            key={player.id}
            className={
              index < players.length - 1 || freeSeats > 0 ? "border-b border-surface-muted" : ""
            }
          >
            <PlayerRow player={player}>
              <View className="h-[26px] justify-center rounded-lg bg-brand-soft px-2.5">
                <Text className="font-body-bold text-xs text-brand-pressed">
                  {t("lobby.joined")}
                </Text>
              </View>
            </PlayerRow>
          </View>
        ))}
        {freeSeats > 0 && (
          <View className="flex-row items-center gap-3 py-2.5">
            <View className="h-11 w-11 items-center justify-center rounded-full border border-dashed border-input-strong">
              <Icon name="add" size={20} color="#4d5b54" />
            </View>
            <View className="flex-1">
              <Text className="font-body-bold text-base text-text-secondary">
                {t("lobby.freeSeats", { value: freeSeats })}
              </Text>
              <Text className="font-body text-sm text-text-secondary">
                {t(match.access === "Closed" ? "lobby.closedHint" : "lobby.openHint")}
              </Text>
            </View>
          </View>
        )}
      </View>
      {match.players.length > SHORT_LIST && (
        <Pressable
          accessibilityRole="button"
          onPress={() => setIsAll(!isAll)}
          className="h-11 justify-center self-start"
        >
          <Text className="font-body-bold text-sm text-brand">
            {isAll ? t("lobby.showLess") : t("lobby.showAll", { value: match.players.length })}
          </Text>
        </Pressable>
      )}
    </>
  );
}
