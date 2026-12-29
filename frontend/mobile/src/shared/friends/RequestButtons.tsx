import { useTranslation } from "react-i18next";
import { Pressable, Text, useWindowDimensions, View } from "react-native";
import { useAnswerFriendMutation } from "@/shared/api/friendsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Icon } from "@/shared/ui/Icon";

// "Decline" and "Accept" for a player who asks to be friends.
export function RequestButtons({ player }: { player: { id: string; name: string } }) {
  const { t } = useTranslation();
  // On a narrow phone the text would leave no place for the position of the player.
  const isNarrow = useWindowDimensions().width < 375;
  const [answer, { isLoading, isSuccess, error }] = useAnswerFriendMutation();
  // After success the buttons go away together with the new list.
  const isDisabled = isLoading || isSuccess;

  return (
    <View className="max-w-[60%] items-end gap-1">
      <View className="flex-row gap-2">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("requests.decline")}: ${player.name}`}
          disabled={isDisabled}
          onPress={() => answer({ id: player.id, answer: "decline" })}
          className="h-11 w-11 items-center justify-center rounded-xl border-[1.5px] border-ink bg-surface active:opacity-80 disabled:opacity-50"
        >
          <Icon name="close" size={20} />
        </Pressable>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("requests.accept")}: ${player.name}`}
          disabled={isDisabled}
          onPress={() => answer({ id: player.id, answer: "accept" })}
          className="h-11 min-w-11 items-center justify-center rounded-xl bg-brand px-3 active:opacity-80 disabled:opacity-50"
        >
          {isNarrow ? (
            <Icon name="check" size={20} color="#ffffff" />
          ) : (
            <Text className="font-body-bold text-sm text-white">{t("requests.accept")}</Text>
          )}
        </Pressable>
      </View>
      <ErrorText error={error} />
    </View>
  );
}
