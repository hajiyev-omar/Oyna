import { useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import {
  useAnswerFriendMutation,
  useAskFriendMutation,
  useGetPlayerQuery,
  useRemoveFriendMutation,
  type PlayerCard,
} from "@/shared/api/friendsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatRating } from "@/shared/lib/format";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Sheet } from "@/shared/ui/Sheet";

// M-09
export default function PlayerScreen() {
  const { t } = useTranslation();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const [isMenuOpen, setIsMenuOpen] = useState(false);
  const {
    data: player,
    error,
    refetch,
  } = useGetPlayerQuery(
    { id, userId: user?.id ?? "" },
    { skip: !user, refetchOnMountOrArgChange: true },
  );

  if (!player) return <LoadState error={error} onRetry={refetch} />;

  return (
    <Screen
      footer={player.friendship === "Self" ? undefined : <FriendshipButtons player={player} />}
    >
      <ScreenHeader title={t("friends.player")}>
        {player.friendship === "Friends" && (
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
      <View className="gap-3">
        <View className="flex-row items-center gap-4">
          <View className="h-20 w-20 items-center justify-center rounded-full bg-surface-muted">
            <Text className="font-body-bold text-[28px] leading-9 text-ink">
              {player.name.slice(0, 1)}
            </Text>
          </View>
          <View className="flex-1 gap-0.5">
            <Text className="font-body-bold text-2xl leading-8 text-ink">{player.name}</Text>
            <Text className="font-body text-sm text-text-secondary">
              {t(`profile.positions.${player.position}`)} · {player.district}
            </Text>
            <Text className="font-body text-xs text-text-secondary">
              {t("friends.since", { year: player.playsSince })}
            </Text>
          </View>
        </View>
        <View className="items-center gap-0.5 rounded-2xl bg-ink px-2 py-3.5">
          <Text className="font-heading text-2xl leading-8 text-lime">
            {player.rating === null ? t("home.newPlayer") : formatRating(player.rating)}
          </Text>
          <Text className="font-body text-xs text-[#c9d6cf]">{t("home.rating")}</Text>
        </View>
        {player.rating === null && <Note tone="neutral">{t("friends.newHint")}</Note>}
      </View>
      <RemoveFriend player={player} isOpen={isMenuOpen} onClose={() => setIsMenuOpen(false)} />
    </Screen>
  );
}

function FriendshipButtons({ player }: { player: PlayerCard }) {
  const { t } = useTranslation();
  const [ask, asking] = useAskFriendMutation();
  const [answer, answering] = useAnswerFriendMutation();
  const { id, friendship } = player;

  if (friendship === "RequestReceived") {
    return (
      <>
        <Text className="font-body text-sm text-text-secondary">{t("friends.asksYou")}</Text>
        <ErrorText error={answering.error} />
        <Button
          title={t("requests.accept")}
          disabled={answering.isLoading}
          onPress={() => answer({ id, answer: "accept" })}
        />
        <Button
          variant="text"
          title={t("requests.decline")}
          disabled={answering.isLoading}
          onPress={() => answer({ id, answer: "decline" })}
        />
      </>
    );
  }

  if (friendship !== "None") {
    return <Note tone="success">{t(`friends.states.${friendship}`)}</Note>;
  }
  return (
    <>
      <ErrorText error={asking.error} />
      <Button
        icon="invite"
        title={t("friends.addToFriends")}
        disabled={asking.isLoading}
        onPress={() => ask(id)}
      />
    </>
  );
}

interface RemoveFriendProps {
  player: PlayerCard;
  isOpen: boolean;
  onClose: () => void;
}

function RemoveFriend({ player, isOpen, onClose }: RemoveFriendProps) {
  const { t } = useTranslation();
  const [removeFriend, { isLoading, error }] = useRemoveFriendMutation();

  async function remove() {
    const result = await removeFriend(player.id);
    if (!result.error) onClose();
  }

  return (
    <Sheet isOpen={isOpen} onClose={onClose}>
      <View className="gap-3 pb-1">
        <Text className="font-body-bold text-lg leading-6 text-ink">
          {t("friends.removeTitle", { name: player.name })}
        </Text>
        <Text className="font-body text-sm text-text-secondary">{t("friends.removeText")}</Text>
        <ErrorText error={error} />
        <Button
          variant="danger"
          title={t("friends.remove")}
          disabled={isLoading}
          onPress={remove}
        />
      </View>
    </Sheet>
  );
}
