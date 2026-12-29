import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { OpenMatch } from "@/shared/api/matchesApi";
import { formatKm, formatRange, pricePerPlayer } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";

export function OpenMatchCard({ match }: { match: OpenMatch }) {
  const { t, i18n } = useTranslation();
  const dayLabel = useDayLabel();
  const { field, neededPosition } = match;

  const details = [
    field.format.replace("x", "×"),
    t(field.indoor ? "fields.isIndoor" : "fields.isOutdoor"),
  ];
  if (match.distanceMeters !== null) {
    details.push(t("fields.km", { value: formatKm(match.distanceMeters, i18n.language) }));
  }

  return (
    <Pressable
      accessibilityRole="button"
      onPress={() => router.push({ pathname: "/matches/[id]", params: { id: match.id } })}
      className="gap-2 rounded-2xl border border-border bg-surface px-4 py-3.5 active:opacity-80"
    >
      <View className="flex-row items-center justify-between gap-2">
        <View className="h-[26px] justify-center rounded-lg bg-surface-muted px-2.5">
          <Text className="font-body-bold text-xs text-text-secondary">
            {dayLabel(match.startsAt)}
          </Text>
        </View>
        <Text className="font-body-bold text-base text-ink">
          ≈ {pricePerPlayer(match.priceMinor, match.capacity)} AZN
        </Text>
      </View>
      <View>
        <Text className="font-body-bold text-base text-ink">
          {field.complexName} · {field.name}
        </Text>
        <Text className="font-body text-sm text-text-secondary">{details.join(" · ")}</Text>
      </View>
      <View className="flex-row items-center justify-between gap-2">
        <View className="flex-1 flex-row flex-wrap items-center gap-2">
          <View className="h-[26px] justify-center rounded-lg bg-warning-soft px-2.5">
            <Text className="font-body-bold text-xs text-warning-text">
              {neededPosition
                ? t(`games.neededPositions.${neededPosition}`)
                : t("games.neededPlayers", { value: match.capacity - match.takenSeats })}
            </Text>
          </View>
          <Text className="font-body text-sm text-text-secondary">
            {formatRange(match.ratingMin, match.ratingMax) || t("newMatch.anyRating")}
          </Text>
        </View>
        <View className="flex-row" accessible={false}>
          {match.players.map((player, index) => (
            <View
              key={player.id}
              className={`h-7 w-7 items-center justify-center rounded-full border-2 border-surface bg-surface-muted ${index > 0 ? "-ml-2" : ""}`}
            >
              <Text className="font-body-bold text-xs text-ink">{player.name.slice(0, 1)}</Text>
            </View>
          ))}
        </View>
      </View>
    </Pressable>
  );
}
