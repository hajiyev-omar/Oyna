import { useTranslation } from "react-i18next";
import { ActivityIndicator, Image, Text, View } from "react-native";
import { useGetEntryPhotoQuery } from "@/shared/api/scannerApi";
import { Button } from "@/shared/ui/Button";

const tones = {
  dark: {
    box: "h-[300px] bg-night-surface",
    letterBox: "h-40 w-40 bg-night-border",
    letter: "text-[64px] text-surface",
    label: "bg-night/70",
    color: "#b8e94a",
  },
  light: {
    box: "h-[220px] bg-surface-muted",
    letterBox: "h-[120px] w-[120px] bg-border",
    letter: "text-5xl text-ink",
    label: "bg-ink/70",
    color: "#187a41",
  },
};

interface Props {
  matchId: string;
  player: { id: string; name: string; hasPhoto: boolean };
  tone: keyof typeof tones;
  isOffline: boolean;
}

// The staff compare the face with this photo.
export function EntryPhoto({ matchId, player, tone, isOffline }: Props) {
  const { t } = useTranslation();
  const { box, letterBox, letter, label, color } = tones[tone];
  const { data, error, isFetching, refetch } = useGetEntryPhotoQuery(
    { matchId, playerId: player.id, isOffline },
    { skip: !player.hasPhoto },
  );

  return (
    <View className="gap-3">
      <View className={`items-center justify-center overflow-hidden rounded-3xl ${box}`}>
        {data ? (
          <Image
            accessibilityLabel={t("scanner.photo")}
            source={{ uri: data }}
            resizeMode="contain"
            className="h-full w-full"
          />
        ) : isFetching ? (
          <ActivityIndicator color={color} />
        ) : (
          <View className={`items-center justify-center rounded-full ${letterBox}`}>
            <Text className={`font-body-bold ${letter}`}>{player.name.slice(0, 1)}</Text>
          </View>
        )}
        <View className={`absolute bottom-3 left-3 h-7 justify-center rounded-lg px-2.5 ${label}`}>
          <Text className="font-body text-xs text-surface">
            {t(
              !player.hasPhoto ? "ticket.noPhoto" : error ? "scanner.photoFailed" : "scanner.photo",
            )}
          </Text>
        </View>
      </View>
      {error && (
        <Button
          variant={tone === "dark" ? "dark" : "outline"}
          icon="refresh"
          title={t("common.retry")}
          onPress={refetch}
        />
      )}
    </View>
  );
}
