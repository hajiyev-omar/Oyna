import { router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import {
  useGetChampionshipGamesQuery,
  useGetChampionshipQuery,
  type Championship,
  type Game,
  type Games,
  type Scorer,
} from "@/shared/api/championshipsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { Bracket } from "@/shared/championships/Bracket";
import { GroupTable } from "@/shared/championships/GroupTable";
import { GameRow, Schedule } from "@/shared/championships/Schedule";
import { useChampionshipText } from "@/shared/championships/useChampionshipText";
import { openPlayer } from "@/shared/friends/PlayerLink";
import { bakuDay, bakuTime, dayName } from "@/shared/lib/format";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Segments } from "@/shared/ui/Segments";

export default function GamesScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const arg = { id, userId: user?.id ?? "" };
  const championship = useGetChampionshipQuery(arg, { skip: !user });
  const games = useGetChampionshipGamesQuery(arg, {
    skip: !user,
    refetchOnMountOrArgChange: true,
    pollingInterval: 60_000,
  });

  if (!championship.data || !games.data) {
    return (
      <LoadState
        error={championship.error ?? games.error}
        onRetry={() => {
          championship.refetch();
          games.refetch();
        }}
      />
    );
  }
  return <Tournament item={championship.data} data={games.data} />;
}

type Tab = "groups" | "playOff" | "schedule" | "goals";

// M-45
function Tournament({ item, data }: { item: Championship; data: Games }) {
  const { t } = useTranslation();
  const text = useChampionshipText();
  const { groups, games, scorers, myNextGame } = data;
  const isLeague = item.system === "League";
  const playOff = games.filter((game) => game.stage !== "Group");
  const thirdPlace = games.find((game) => game.stage === "ThirdPlace");

  const tabs: Tab[] = ["schedule", "goals"];
  if (playOff.length > 0) tabs.unshift("playOff");
  if (groups.length > 0) tabs.unshift("groups");
  // The play-off is opened first when all games of the groups are over.
  const isPlayOffNow =
    playOff.length > 0 && games.every((game) => game.stage !== "Group" || game.result);
  const [chosen, setChosen] = useState<Tab>();
  const tab = chosen ?? (isPlayOffNow ? "playOff" : tabs[0]);

  const nextGame = games.find((game) => game.id === myNextGame?.gameId);

  return (
    <Screen>
      <ScreenHeader title={text.name(item)} subtitle={`${text.status(item)} · ${text.dates(item)}`}>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("championships.about")}
          onPress={() =>
            // This screen can be opened from the page of the championship: then it goes back there.
            router.dismissTo({ pathname: "/championships/[id]", params: { id: item.id } })
          }
          className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
        >
          <Icon name="info" />
        </Pressable>
      </ScreenHeader>
      <View className="gap-3">
        <Segments
          options={tabs.map((value) => ({
            value,
            title: t(
              value === "groups" && isLeague
                ? "championships.tabs.table"
                : `championships.tabs.${value}`,
            ),
          }))}
          value={tab}
          onChange={setChosen}
        />

        {games.length === 0 && (
          <Text className="py-6 text-center font-body text-base text-text-secondary">
            {t("championships.noGames")}
          </Text>
        )}
        {tab === "groups" &&
          groups.map((group) => (
            <GroupTable
              key={group.name}
              title={isLeague ? undefined : t("championships.group", { name: group.name })}
              rows={group.rows}
              winners={isLeague ? 1 : 2}
            />
          ))}
        {tab === "playOff" && (
          <>
            <Bracket games={playOff} />
            {thirdPlace && (
              <View className="rounded-2xl border border-border bg-surface px-4 py-1">
                <GameRow isLast game={thirdPlace} isLeague={false} />
              </View>
            )}
            {playOff.some((game) => game.isLive) && (
              <View className="flex-row items-center gap-2">
                <View className="h-3 w-3 rounded border-2 border-brand" />
                <Text className="font-body text-[13px] text-text-secondary">
                  {t("championships.live")}
                </Text>
              </View>
            )}
          </>
        )}
        {tab === "schedule" && <Schedule games={games} isLeague={isLeague} />}
        {tab === "goals" && games.length > 0 && <Goals scorers={scorers} />}

        {(tab === "groups" || tab === "playOff") && nextGame && (
          <NextGame game={nextGame} myTeamId={myNextGame?.teamId} isLeague={isLeague} />
        )}
      </View>
    </Screen>
  );
}

function Goals({ scorers }: { scorers: Scorer[] }) {
  const { t } = useTranslation();

  if (scorers.length === 0) {
    return (
      <Text className="py-6 text-center font-body text-base text-text-secondary">
        {t("championships.noGoals")}
      </Text>
    );
  }
  return (
    <View className="rounded-2xl border border-border bg-surface px-4 py-1">
      {scorers.map((scorer, index) => (
        <Pressable
          key={scorer.playerId}
          accessibilityRole="button"
          onPress={() => openPlayer({ id: scorer.playerId })}
          className={`flex-row items-center gap-3 py-2.5 active:opacity-80 ${index < scorers.length - 1 ? "border-b border-surface-muted" : ""}`}
        >
          <View className="h-10 w-10 items-center justify-center rounded-full bg-surface-muted">
            <Text className="font-body-bold text-[15px] text-ink">{scorer.name.slice(0, 1)}</Text>
          </View>
          <View className="flex-1">
            <Text className="font-body-bold text-base text-ink">{scorer.name}</Text>
            <Text className="font-body text-sm text-text-secondary">{scorer.team.name}</Text>
          </View>
          <Text className="font-heading text-xl leading-7 text-brand">{scorer.goals}</Text>
        </Pressable>
      ))}
    </View>
  );
}

interface NextGameProps {
  game: Game;
  myTeamId?: string;
  isLeague: boolean;
}

function NextGame({ game, myTeamId, isLeague }: NextGameProps) {
  const { t } = useTranslation();
  const text = useChampionshipText();
  const { slot } = game;
  const opponent = game.teamA?.id === myTeamId ? game.teamB : game.teamA;
  const day = slot && bakuDay(slot.startsAt);

  return (
    <>
      <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
        {t("championships.yourNextGame")}
      </Text>
      <View className="flex-row items-center gap-3 rounded-2xl border border-border bg-surface px-4 py-3.5">
        <View className="h-10 w-10 items-center justify-center rounded-xl bg-brand-soft">
          <Icon name="calendar" size={20} color="#187a41" />
        </View>
        <View className="flex-1">
          <Text className="font-body-bold text-base text-ink">
            {text.stage(game, isLeague)} · {opponent?.name ?? "?"}
          </Text>
          <Text className="font-body text-sm text-text-secondary">
            {slot && day
              ? `${t(`days.${dayName(day)}`)}, ${text.day(day)} · ${bakuTime(slot.startsAt)}`
              : t("championships.noTime")}
          </Text>
          {slot && (
            <Text className="font-body text-sm text-text-secondary">
              {slot.complexName} · {slot.fieldName}
            </Text>
          )}
        </View>
      </View>
    </>
  );
}
