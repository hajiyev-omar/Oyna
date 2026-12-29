import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { MatchPlayer } from "@/shared/api/matchesApi";
import { openPlayer } from "@/shared/friends/PlayerLink";
import { formatRating } from "@/shared/lib/format";

// Of the visible ratings only, null when all players are new.
export function averageRating(players: MatchPlayer[]) {
  const ratings = players.flatMap((player) => player.rating ?? []);
  if (ratings.length === 0) return null;
  return Math.round(ratings.reduce((sum, rating) => sum + rating, 0) / ratings.length);
}

interface Props {
  // The captain of the match always plays on side A.
  sideA: MatchPlayer[];
  sideB: MatchPlayer[];
  captainB?: MatchPlayer;
  userId: string;
  // Moves a player to the other side. Without it a player opens their card.
  onPlayerPress?: (player: MatchPlayer) => void;
  onCaptainPress?: () => void;
}

export function Sides({ sideA, sideB, captainB, userId, onPlayerPress, onCaptainPress }: Props) {
  const { t } = useTranslation();
  const captainA = sideA.find((player) => player.isCaptain);

  const nameOf = (player?: MatchPlayer) =>
    player ? (player.id === userId ? t("split.you", { name: player.name }) : player.name) : "—";

  return (
    <>
      <View className="flex-row gap-2.5">
        <Side players={sideA} onPlayerPress={onPlayerPress} />
        <Side players={sideB} isDark onPlayerPress={onPlayerPress} />
      </View>
      <View className="rounded-2xl border border-border bg-surface px-4 py-1">
        <View className="flex-row items-center justify-between gap-3 border-b border-surface-muted py-3">
          <Text className="font-body text-sm text-text-secondary">{t("split.captainA")}</Text>
          <Text className="flex-1 text-right font-body-bold text-sm text-ink">
            {nameOf(captainA)}
          </Text>
        </View>
        <Pressable
          accessibilityRole={onCaptainPress ? "button" : undefined}
          disabled={!onCaptainPress}
          onPress={onCaptainPress}
          className="min-h-11 flex-row items-center justify-between gap-3 py-3 active:opacity-80"
        >
          <Text className="font-body text-sm text-text-secondary">{t("split.captainB")}</Text>
          <Text
            className={`flex-1 text-right font-body-bold text-sm ${onCaptainPress ? "text-brand" : "text-ink"}`}
          >
            {nameOf(captainB)}
            {onCaptainPress && ` · ${t("split.change")}`}
          </Text>
        </Pressable>
      </View>
    </>
  );
}

interface SideProps {
  players: MatchPlayer[];
  isDark?: boolean;
  onPlayerPress?: (player: MatchPlayer) => void;
}

function Side({ players, isDark, onPlayerPress }: SideProps) {
  const { t } = useTranslation();
  const average = averageRating(players);
  // The captain of the match cannot change the side.
  const isPressable = (player: MatchPlayer) => !onPlayerPress || !player.isCaptain;
  const text = isDark ? "text-surface" : "text-ink";
  const secondary = isDark ? "text-[#c9d6cf]" : "text-text-secondary";

  return (
    <View
      className={`flex-1 rounded-2xl border px-3.5 pb-1.5 pt-3.5 ${isDark ? "border-ink bg-ink" : "border-border bg-surface"}`}
    >
      <Text className={`font-body text-sm ${secondary}`}>
        {t(isDark ? "split.sideB" : "split.sideA")} · {players.length}
      </Text>
      <Text
        className={`mb-1.5 font-heading text-2xl leading-8 ${isDark ? "text-lime" : "text-ink"}`}
      >
        {average === null ? "—" : formatRating(average)}
      </Text>
      {players.map((player, index) => (
        <Pressable
          key={player.id}
          accessibilityRole={isPressable(player) ? "button" : undefined}
          disabled={!isPressable(player)}
          onPress={() => (onPlayerPress ?? openPlayer)(player)}
          className={`h-11 flex-row items-center justify-between gap-2 active:opacity-80 ${index < players.length - 1 ? (isDark ? "border-b border-[#2b4a3c]" : "border-b border-surface-muted") : ""}`}
        >
          <Text numberOfLines={1} className={`flex-1 font-body-bold text-sm ${text}`}>
            {player.name}
          </Text>
          <Text className={`font-body text-sm ${secondary}`}>
            {player.rating === null ? t("split.new") : formatRating(player.rating)}
          </Text>
        </Pressable>
      ))}
    </View>
  );
}
