import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { Match } from "@/shared/api/matchesApi";
import { openPlayer } from "@/shared/friends/PlayerLink";
import { Icon } from "@/shared/ui/Icon";
import { PlayerRow } from "./PlayerRow";

// So many players are shown before the list is opened.
const SHORT_LIST = 4;

interface Props {
  match: Match;
  // The text under the free places. Without it they are not shown.
  freeHint?: string;
}

export function MatchPlayers({ match, freeHint }: Props) {
  const { t } = useTranslation();
  const [isAll, setIsAll] = useState(false);

  const players = isAll ? match.players : match.players.slice(0, SHORT_LIST);
  const freeSeats = freeHint ? match.capacity - match.takenSeats : 0;

  return (
    <>
      <View className="rounded-2xl border border-border bg-surface px-4 py-1">
        {players.map((player, index) => (
          <Pressable
            key={player.id}
            accessibilityRole="button"
            accessibilityLabel={player.name}
            onPress={() => openPlayer(player)}
            className={`active:opacity-80 ${index < players.length - 1 || freeSeats > 0 ? "border-b border-surface-muted" : ""}`}
          >
            <PlayerRow player={player}>
              <View className="h-[26px] justify-center rounded-lg bg-brand-soft px-2.5">
                <Text className="font-body-bold text-xs text-brand-pressed">
                  {t("lobby.joined")}
                </Text>
              </View>
            </PlayerRow>
          </Pressable>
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
              <Text className="font-body text-sm text-text-secondary">{freeHint}</Text>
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
