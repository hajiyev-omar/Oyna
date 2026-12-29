import { router } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useRemovePlayerMutation, type Match, type MatchPlayer } from "@/shared/api/matchesApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Button } from "@/shared/ui/Button";
import { Icon, type IconName } from "@/shared/ui/Icon";
import { Sheet } from "@/shared/ui/Sheet";
import { PlayerRow } from "./PlayerRow";

interface Props {
  match: Match;
  onClose: () => void;
}

// It is mounted only while it is open, so it always starts with the menu.
export function CaptainMenu({ match, onClose }: Props) {
  const { t } = useTranslation();
  const [isRemoving, setIsRemoving] = useState(false);
  const [player, setPlayer] = useState<MatchPlayer>();
  const [removePlayer, { isLoading, error, reset }] = useRemovePlayerMutation();
  const others = match.players.filter((item) => !item.isCaptain);

  async function remove(playerId: string) {
    const result = await removePlayer({ matchId: match.id, playerId });
    if (!result.error) onClose();
  }

  function open(
    pathname: "/matches/[id]/conditions" | "/matches/[id]/hand-over" | "/matches/[id]/cancel",
  ) {
    onClose();
    router.push({ pathname, params: { id: match.id } });
  }

  return (
    <Sheet isOpen onClose={onClose}>
      {player ? (
        <View className="gap-3 pb-2">
          <Text accessibilityRole="header" className="font-heading text-2xl leading-8 text-ink">
            {t("lobby.removeQuestion", { name: player.name })}
          </Text>
          <Text className="font-body text-base text-text-secondary">{t("lobby.removeText")}</Text>
          <ErrorText error={error} />
          <Button
            title={t("lobby.removeConfirm")}
            disabled={isLoading}
            onPress={() => remove(player.id)}
          />
          <Button
            variant="text"
            title={t("common.back")}
            onPress={() => {
              setPlayer(undefined);
              reset();
            }}
          />
        </View>
      ) : isRemoving ? (
        <>
          <Text className="font-body text-xs text-text-secondary">{t("lobby.removeWho")}</Text>
          {others.map((item) => (
            <Pressable
              key={item.id}
              accessibilityRole="button"
              onPress={() => setPlayer(item)}
              className="border-b border-surface-muted active:opacity-80"
            >
              <PlayerRow player={item}>
                <Icon name="forward" size={20} color="#4d5b54" />
              </PlayerRow>
            </Pressable>
          ))}
        </>
      ) : (
        <>
          <Text className="font-body text-xs text-text-secondary">{t("lobby.youAreCaptain")}</Text>
          <MenuItem
            icon="edit"
            title={t("lobby.changeConditions")}
            hint={t("lobby.changeConditionsHint")}
            onPress={() => open("/matches/[id]/conditions")}
          />
          {others.length > 0 && (
            <MenuItem
              icon="person"
              title={t("lobby.removePlayer")}
              hint={t("lobby.removePlayerHint")}
              onPress={() => setIsRemoving(true)}
            />
          )}
          {others.length > 0 && (
            <MenuItem
              icon="invite"
              title={t("handOver.title")}
              hint={t("handOver.menuHint")}
              onPress={() => open("/matches/[id]/hand-over")}
            />
          )}
          <MenuItem
            icon="cancel"
            title={t("cancelMatch.title")}
            hint={t("cancelMatch.menuHint")}
            onPress={() => open("/matches/[id]/cancel")}
          />
        </>
      )}
    </Sheet>
  );
}

interface MenuItemProps {
  icon: IconName;
  title: string;
  hint: string;
  onPress: () => void;
}

function MenuItem({ icon, title, hint, onPress }: MenuItemProps) {
  return (
    <Pressable
      accessibilityRole="button"
      onPress={onPress}
      className="flex-row items-center gap-3 border-b border-surface-muted py-2.5 active:opacity-80"
    >
      <View className="h-10 w-10 items-center justify-center rounded-xl bg-surface-muted">
        <Icon name={icon} size={20} />
      </View>
      <View className="flex-1">
        <Text className="font-body-bold text-base text-ink">{title}</Text>
        <Text className="font-body text-sm text-text-secondary">{hint}</Text>
      </View>
      <Icon name="forward" size={20} color="#4d5b54" />
    </Pressable>
  );
}
