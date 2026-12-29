import { router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, ScrollView, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useGetMatchQuery } from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { bakuDay, bakuTime, dayName, formatDay } from "@/shared/lib/format";
import { CaptainMenu } from "@/shared/matches/CaptainMenu";
import { GatheringCard } from "@/shared/matches/GatheringCard";
import { MatchCancelled } from "@/shared/matches/MatchCancelled";
import { MatchPlayers } from "@/shared/matches/MatchPlayers";
import { RequestClosed, RequestSent } from "@/shared/matches/MatchRequest";
import { OpenMatchView } from "@/shared/matches/OpenMatchView";
import { Sides } from "@/shared/matches/Sides";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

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
  const { membership } = match.me;

  if (user && membership !== "Member" && match.status === "Active" && !isStarted) {
    if (membership === "RequestSent") return <RequestSent match={match} />;
    // When a place is free again, the player can ask again.
    if (membership === "RequestClosed" && match.takenSeats >= match.capacity) {
      return <RequestClosed match={match} />;
    }
    return <OpenMatchView match={match} userId={user.id} />;
  }

  const canInvite =
    membership === "Member" &&
    match.status === "Active" &&
    !isStarted &&
    match.takenSeats < match.capacity;
  const { split } = match;
  // Sides that were never confirmed can still be made during the game: without them there is no score.
  const canSplit =
    match.me.isCaptain &&
    match.status === "Active" &&
    match.players.length > 1 &&
    (match.takenSeats >= match.capacity || match.gathering.isOver) &&
    !(isStarted && split);
  const isEntryOpen = Date.parse(match.serverTime) >= Date.parse(match.entryOpensAt);
  const canLeave =
    membership === "Member" && !match.me.isCaptain && match.status === "Active" && !isStarted;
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
          {canManage && !!match.me.requestCount && (
            <Pressable
              accessibilityRole="button"
              onPress={() =>
                router.push({ pathname: "/matches/[id]/requests", params: { id: match.id } })
              }
              className="flex-row items-center gap-3 rounded-2xl border border-border bg-surface px-4 py-3 active:opacity-80"
            >
              <View className="h-7 min-w-7 items-center justify-center rounded-full bg-brand px-2">
                <Text className="font-body-bold text-sm text-white">{match.me.requestCount}</Text>
              </View>
              <Text className="flex-1 font-body-bold text-base text-ink">
                {t("requests.waiting")}
              </Text>
              <Icon name="forward" size={20} color="#4d5b54" />
            </Pressable>
          )}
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
          {canSplit && (
            <Button
              variant="outline"
              icon="split"
              title={t(split ? "split.changeSides" : "split.title")}
              onPress={() =>
                router.push({ pathname: "/matches/[id]/split", params: { id: match.id } })
              }
            />
          )}
          {split && user ? (
            <Sides
              sideA={match.players.filter((player) => split.sideA.playerIds.includes(player.id))}
              sideB={match.players.filter((player) => split.sideB.playerIds.includes(player.id))}
              captainB={match.players.find((player) => player.id === split.sideB.captainId)}
              userId={user.id}
            />
          ) : (
            <MatchPlayers
              match={match}
              freeHint={
                isStarted
                  ? undefined
                  : t(match.access === "Closed" ? "lobby.closedHint" : "lobby.openHint")
              }
            />
          )}
          {canLeave && (
            <Button
              variant="text"
              title={t("leave.title")}
              onPress={() =>
                router.push({ pathname: "/matches/[id]/leave", params: { id: match.id } })
              }
            />
          )}
        </View>
      </ScrollView>

      {membership === "Member" && match.status === "Active" && (
        <View
          className="border-t border-border bg-surface px-5 pt-3.5"
          style={{ paddingBottom: Math.max(bottom, 16) }}
        >
          <Button
            icon="qr"
            variant={isEntryOpen ? "primary" : "outline"}
            title={
              isEntryOpen
                ? t("ticket.short")
                : t("ticket.opensAt", { time: bakuTime(match.entryOpensAt) })
            }
            onPress={() =>
              router.push({ pathname: "/matches/[id]/ticket", params: { id: match.id } })
            }
          />
        </View>
      )}

      {membership === "Member" && match.status === "Finished" && (
        <View
          className="border-t border-border bg-surface px-5 pt-3.5"
          style={{ paddingBottom: Math.max(bottom, 16) }}
        >
          <Button
            icon="ball"
            title={t("result.title")}
            onPress={() =>
              router.push({ pathname: "/matches/[id]/result", params: { id: match.id } })
            }
          />
        </View>
      )}

      {isMenuOpen && canManage && (
        <CaptainMenu match={match} onClose={() => setIsMenuOpen(false)} />
      )}
    </View>
  );
}
