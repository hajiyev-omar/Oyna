import { router, useFocusEffect } from "expo-router";
import { useCallback, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Pressable, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  useGetMyMatchesQuery,
  useGetPastMatchesInfiniteQuery,
  useWithdrawRequestMutation,
  type MatchCard,
  type MyMatchCard,
  type MyMatches,
  type PastMatchCard,
} from "@/shared/api/matchesApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { bakuTime } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { Icon, type IconName } from "@/shared/ui/Icon";
import { GamesHeader } from "./GamesHeader";
import { PastMatchRow } from "./PastMatchRow";

const open = (id: string) => router.push({ pathname: "/matches/[id]", params: { id } });

function openPast({ id, result, actionNeeded }: PastMatchCard) {
  // A cancelled match has no result.
  if (!result) return open(id);
  const pathname = actionNeeded === "SendScore" ? "/matches/[id]/score" : "/matches/[id]/result";
  router.push({ pathname, params: { id } });
}

export function MyGames({ userId }: { userId: string }) {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const mine = useGetMyMatchesQuery(userId);
  const past = useGetPastMatchesInfiniteQuery(userId);
  const pastItems = past.data?.pages.flatMap((page) => page.items) ?? [];

  // The captain may have answered while this tab was in the background.
  const { refetch: refetchMine } = mine;
  const { refetch: refetchPast } = past;
  const refresh = useCallback(() => {
    refetchMine();
    refetchPast();
  }, [refetchMine, refetchPast]);
  useFocusEffect(refresh);

  return (
    <FlatList
      className="flex-1 bg-background"
      contentContainerStyle={{ padding: 20, paddingTop: top + 10 }}
      data={pastItems}
      keyExtractor={(match) => match.id}
      renderItem={({ item, index }) => (
        <PastMatchRow
          match={item}
          isFirst={index === 0}
          isLast={index === pastItems.length - 1}
          onPress={() => openPast(item)}
        />
      )}
      onEndReached={() => {
        if (past.hasNextPage && !past.isFetching && !past.isError) past.fetchNextPage();
      }}
      refreshing={mine.isFetching && !mine.isLoading}
      onRefresh={refresh}
      ListHeaderComponent={
        <View className="gap-3 pb-3">
          <GamesHeader mode="mine" />
          {mine.data ? (
            <Unfinished matches={mine.data} />
          ) : mine.isError ? (
            <>
              <ErrorText error={mine.error} />
              <Button title={t("common.retry")} onPress={refresh} />
            </>
          ) : (
            <ActivityIndicator color="#187a41" className="py-6" />
          )}
          {pastItems.length > 0 && <Title>{t("games.past")}</Title>}
        </View>
      }
      ListFooterComponent={
        // Without the first list its error is already on the screen.
        past.isError && mine.data ? (
          <View className="gap-3 pt-3">
            <ErrorText error={past.error} />
            <Button title={t("common.retry")} onPress={past.refetch} />
          </View>
        ) : past.isFetchingNextPage ? (
          <ActivityIndicator color="#187a41" className="py-6" />
        ) : undefined
      }
    />
  );
}

function Unfinished({ matches }: { matches: MyMatches }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const [withdraw, withdrawing] = useWithdrawRequestMutation();
  const { invitations, requests, serverTime } = matches;
  const [next, ...later] = matches.upcoming;

  return (
    <>
      {invitations.length > 0 && (
        <>
          <Title>{t("games.invitations")}</Title>
          <Rows>
            {invitations.map((match) => (
              <Row
                key={match.id}
                icon="invite"
                match={match}
                text={`${dayLabel(match.startsAt)} · ${t("games.invitedBy", { name: match.invitedBy })}`}
              >
                <Icon name="forward" size={20} color="#4d5b54" />
              </Row>
            ))}
          </Rows>
        </>
      )}

      <Title>{t("games.upcoming")}</Title>
      {next && (
        <>
          <NextMatch match={next} isPlaying={Date.parse(next.startsAt) <= Date.parse(serverTime)} />
          {Date.parse(next.entryOpensAt) <= Date.parse(serverTime) && (
            <Button
              icon="qr"
              title={t("ticket.short")}
              onPress={() =>
                router.push({ pathname: "/matches/[id]/ticket", params: { id: next.id } })
              }
            />
          )}
        </>
      )}
      {later.length + requests.length > 0 && (
        <Rows>
          {later.map((match) => (
            <Row
              key={match.id}
              icon="ball"
              match={match}
              text={`${dayLabel(match.startsAt)} · ${match.takenSeats} / ${match.capacity}`}
            >
              <Icon name="forward" size={20} color="#4d5b54" />
            </Row>
          ))}
          {requests.map((match) => (
            <Row
              key={match.id}
              icon="clock"
              match={match}
              text={`${dayLabel(match.startsAt)} · ${t("games.requestWaits")}`}
            >
              <Pressable
                accessibilityRole="button"
                accessibilityLabel={`${t("games.withdraw")}: ${match.field.complexName}`}
                disabled={withdrawing.isLoading}
                onPress={() => withdraw(match.id)}
                className="h-11 justify-center active:opacity-80 disabled:opacity-50"
              >
                <Text className="font-body-bold text-sm text-brand">{t("games.withdraw")}</Text>
              </Pressable>
            </Row>
          ))}
        </Rows>
      )}
      <ErrorText error={withdrawing.error} />
      {!next && requests.length === 0 && (
        <Text className="py-4 font-body text-base text-text-secondary">
          {t("games.noUpcoming")}
        </Text>
      )}
    </>
  );
}

function NextMatch({ match, isPlaying }: { match: MyMatchCard; isPlaying: boolean }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();

  return (
    <Pressable
      accessibilityRole="button"
      onPress={() => open(match.id)}
      className="gap-2.5 rounded-2xl bg-ink px-4 py-3.5 active:opacity-80"
    >
      <View className="flex-row items-center justify-between gap-2">
        <Text className="font-body text-sm text-[#c9d6cf]">{dayLabel(match.startsAt)}</Text>
        <View className="h-[26px] justify-center rounded-lg bg-lime px-2.5">
          <Text className="font-body-bold text-xs text-ink">
            {t(isPlaying ? "lobby.playing" : "lobby.joined")}
          </Text>
        </View>
      </View>
      <Text className="font-body-bold text-lg leading-6 text-surface">
        {match.field.complexName} · {match.field.name}
      </Text>
      <View className="flex-row items-center justify-between gap-2">
        <Text className="font-body text-sm text-[#c9d6cf]">
          {t("lobby.joined")} {match.takenSeats} / {match.capacity}
        </Text>
        <Text className="font-body-bold text-sm text-lime">
          {t("games.entry", { time: bakuTime(match.entryOpensAt) })}
        </Text>
      </View>
      <View className="h-1.5 overflow-hidden rounded-full bg-[#2b4a3c]">
        <View
          className="h-1.5 rounded-full bg-lime"
          style={{ width: `${Math.min(100, (match.takenSeats / match.capacity) * 100)}%` }}
        />
      </View>
    </Pressable>
  );
}

const Title = ({ children }: { children: string }) => (
  <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
    {children}
  </Text>
);

const Rows = ({ children }: { children: ReactNode }) => (
  <View className="rounded-2xl border border-border bg-surface px-4 py-1">{children}</View>
);

interface RowProps {
  icon: IconName;
  match: MatchCard;
  text: string;
  // An icon or a button on the right.
  children: ReactNode;
}

function Row({ icon, match, text, children }: RowProps) {
  return (
    <View className="flex-row items-center gap-3 py-2.5">
      <Pressable
        accessibilityRole="button"
        onPress={() => open(match.id)}
        className="flex-1 flex-row items-center gap-3 active:opacity-80"
      >
        <View
          className={`h-10 w-10 items-center justify-center rounded-xl ${icon === "clock" ? "bg-surface-muted" : "bg-brand-soft"}`}
        >
          <Icon name={icon} size={20} color={icon === "clock" ? "#0f2a1f" : "#187a41"} />
        </View>
        <View className="flex-1">
          <Text className="font-body-bold text-base text-ink">
            {match.field.complexName} · {match.field.name}
          </Text>
          <Text className="font-body text-sm text-text-secondary">{text}</Text>
        </View>
      </Pressable>
      {children}
    </View>
  );
}
