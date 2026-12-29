import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Pressable } from "react-native";
import type { Section } from "@/shared/api/forumApi";
import { Icon } from "@/shared/ui/Icon";

export function NewTopicButton({ section }: { section?: Section }) {
  const { t } = useTranslation();

  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={t("forum.newTopic")}
      onPress={() => router.push({ pathname: "/forum/new", params: { section } })}
      className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
    >
      <Icon name="add" />
    </Pressable>
  );
}
