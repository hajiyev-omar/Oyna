import { router } from "expo-router";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { Segments } from "@/shared/ui/Segments";

export type GamesMode = "open" | "mine";

interface Props {
  mode: GamesMode;
  // A button on the right.
  children?: ReactNode;
}

export function GamesHeader({ mode, children }: Props) {
  const { t } = useTranslation();

  return (
    <>
      <View className="min-h-11 flex-row items-center justify-between">
        <Text
          accessibilityRole="header"
          className="font-heading text-[32px] leading-[44px] text-ink"
        >
          {t("games.title")}
        </Text>
        {children}
      </View>
      <Segments
        options={[
          { value: "open", title: t("games.open") },
          { value: "mine", title: t("games.mine") },
        ]}
        value={mode}
        // The mode is in the address, so other screens can open the list they need.
        onChange={(value: GamesMode) => router.setParams({ mode: value })}
      />
    </>
  );
}
