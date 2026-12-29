import type { SerializedError } from "@reduxjs/toolkit";
import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { useTranslation } from "react-i18next";
import { Pressable, Text, useWindowDimensions, View } from "react-native";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Icon } from "./Icon";

interface Props {
  // Whose request it is, for screen readers
  name: string;
  disabled: boolean;
  error?: FetchBaseQueryError | SerializedError;
  onAnswer: (answer: "accept" | "decline") => void;
}

// "Decline" and "Accept" on the right of a player.
export function AnswerButtons({ name, disabled, error, onAnswer }: Props) {
  const { t } = useTranslation();
  // On a narrow phone the text would leave no place for the position of the player.
  const isNarrow = useWindowDimensions().width < 375;

  return (
    <View className="max-w-[60%] items-end gap-1">
      <View className="flex-row gap-2">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("requests.decline")}: ${name}`}
          disabled={disabled}
          onPress={() => onAnswer("decline")}
          className="h-11 w-11 items-center justify-center rounded-xl border-[1.5px] border-ink bg-surface active:opacity-80 disabled:opacity-50"
        >
          <Icon name="close" size={20} />
        </Pressable>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("requests.accept")}: ${name}`}
          disabled={disabled}
          onPress={() => onAnswer("accept")}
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
