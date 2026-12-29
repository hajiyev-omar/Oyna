import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";

const MAX_GOALS = 99;

interface Props {
  title: string;
  isMine: boolean;
  isDark?: boolean;
  value: number;
  onChange: (value: number) => void;
}

export function Goals({ title, isMine, isDark, value, onChange }: Props) {
  const { t } = useTranslation();
  const button = `h-11 w-11 items-center justify-center rounded-full active:opacity-80 disabled:opacity-40 ${isDark ? "bg-[#2b4a3c]" : "bg-surface-muted"}`;
  const sign = `font-body-bold text-[22px] leading-7 ${isDark ? "text-surface" : "text-ink"}`;

  return (
    <View
      className={`flex-1 items-center gap-2 rounded-2xl px-2 py-4 ${isDark ? "border border-ink bg-ink" : "border border-border bg-surface"}`}
    >
      <Text className={`font-body text-sm ${isDark ? "text-[#c9d6cf]" : "text-text-secondary"}`}>
        {isMine ? t("score.mySide", { side: title }) : title}
      </Text>
      <Text
        accessibilityLiveRegion="polite"
        className={`font-heading text-[56px] leading-[72px] ${isDark ? "text-lime" : "text-ink"}`}
      >
        {value}
      </Text>
      <View className="flex-row gap-3">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("score.less", { side: title })}
          disabled={value === 0}
          onPress={() => onChange(value - 1)}
          className={button}
        >
          <Text className={sign}>−</Text>
        </Pressable>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("score.more", { side: title })}
          disabled={value === MAX_GOALS}
          onPress={() => onChange(value + 1)}
          className={button}
        >
          <Text className={sign}>+</Text>
        </Pressable>
      </View>
    </View>
  );
}
