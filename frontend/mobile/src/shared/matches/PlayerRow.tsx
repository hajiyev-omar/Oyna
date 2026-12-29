import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { MatchPlayer } from "@/shared/api/matchesApi";
import { formatRating } from "@/shared/lib/format";

interface Props {
  // A player of a match or a friend.
  player: Pick<MatchPlayer, "name" | "position" | "rating"> &
    Partial<Pick<MatchPlayer, "isCaptain" | "isWrittenIn">>;
  // A label or an icon on the right.
  children?: ReactNode;
}

export function PlayerRow({ player, children }: Props) {
  const { t } = useTranslation();

  const details = [
    t(`profile.positions.${player.position}`),
    player.rating === null ? t("home.newPlayer") : formatRating(player.rating),
  ];
  if (player.isWrittenIn) details.push(t("lobby.writtenIn"));

  return (
    <View className="flex-row items-center gap-3 py-2.5">
      <View className="h-11 w-11 items-center justify-center rounded-full bg-surface-muted">
        <Text className="font-body-bold text-base text-ink">{player.name.slice(0, 1)}</Text>
      </View>
      <View className="flex-1">
        <Text className="font-body-bold text-base text-ink">
          {player.name}
          {player.isCaptain && (
            <Text className="font-body text-xs text-brand"> · {t("lobby.captain")}</Text>
          )}
        </Text>
        <Text className="font-body text-sm text-text-secondary">{details.join(" · ")}</Text>
      </View>
      {children}
    </View>
  );
}
