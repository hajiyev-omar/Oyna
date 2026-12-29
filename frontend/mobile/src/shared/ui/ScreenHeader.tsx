import { router } from "expo-router";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { Icon } from "./Icon";

// A screen opened by a link has no screen before it.
export const goBack = () => (router.canGoBack() ? router.back() : router.replace("/"));

interface Props {
  title: string;
  subtitle?: string;
  onBack?: () => void;
  // A button on the right.
  children?: ReactNode;
}

export function ScreenHeader({ title, subtitle, onBack = goBack, children }: Props) {
  const { t } = useTranslation();

  return (
    <View className="mb-4 flex-row items-center gap-3">
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={t("common.back")}
        onPress={onBack}
        className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
      >
        <Icon name="back" />
      </Pressable>
      <View className="flex-1">
        {subtitle && (
          <Text numberOfLines={2} className="font-body text-xs text-text-secondary">
            {subtitle}
          </Text>
        )}
        <Text accessibilityRole="header" className="font-heading text-2xl leading-8 text-ink">
          {title}
        </Text>
      </View>
      {children}
    </View>
  );
}
