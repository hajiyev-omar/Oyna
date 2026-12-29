import { router } from "expo-router";
import type { ReactNode } from "react";
import { Pressable, View } from "react-native";
import type { Friend } from "@/shared/api/friendsApi";
import { PlayerRow } from "@/shared/matches/PlayerRow";

export const openPlayer = (player: { id: string }) =>
  router.push({ pathname: "/players/[id]", params: { id: player.id } });

interface Props {
  player: Omit<Friend, "district">;
  // Buttons on the right. They are not a part of the link.
  children?: ReactNode;
}

// A row that opens the card of the player.
export function PlayerLink({ player, children }: Props) {
  return (
    <View className="flex-row items-center gap-2">
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={player.name}
        onPress={() => openPlayer(player)}
        className="flex-1 active:opacity-80"
      >
        <PlayerRow player={player} />
      </Pressable>
      {children}
    </View>
  );
}
