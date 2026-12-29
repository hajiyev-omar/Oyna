import { router, useFocusEffect } from "expo-router";
import { useCallback } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useGetForumQuery, type Section } from "@/shared/api/forumApi";
import { useAuth } from "@/shared/auth/authSlice";
import { NewTopicButton } from "@/shared/forum/NewTopicButton";
import { Icon, type IconName } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

const icons: Record<Section, IconName> = {
  Reviews: "field",
  Search: "invite",
  Tactics: "chart",
  About: "message",
};

export default function ForumScreen() {
  const { user } = useAuth();
  return user && <Forum userId={user.id} />;
}

// M-38
function Forum({ userId }: { userId: string }) {
  const { t } = useTranslation();
  const { data, error, refetch } = useGetForumQuery(userId);

  // The numbers change while the screen is in the background.
  useFocusEffect(
    useCallback(() => {
      refetch();
    }, [refetch]),
  );

  if (!data) return <LoadState error={error} onRetry={refetch} />;

  return (
    <Screen>
      <ScreenHeader title={t("forum.title")}>
        <NewTopicButton />
      </ScreenHeader>
      <View className="gap-3.5">
        <View className="flex-row flex-wrap justify-between gap-y-2.5">
          {data.sections.map(({ section, topics }) => (
            <Pressable
              key={section}
              accessibilityRole="button"
              onPress={() => router.push({ pathname: "/forum/topics", params: { section } })}
              className="w-[48.5%] gap-2.5 rounded-2xl border border-border bg-surface p-3.5 active:opacity-80"
            >
              <View className="h-10 w-10 items-center justify-center rounded-xl bg-brand-soft">
                <Icon name={icons[section]} color="#187a41" />
              </View>
              <Text className="font-body-bold text-[15px] leading-5 text-ink">
                {t(`forum.sections.${section}`)}
              </Text>
              <Text className="font-body text-[13px] text-text-secondary">
                {t("forum.topicCount", { value: topics })}
              </Text>
            </Pressable>
          ))}
        </View>

        {data.popular.length > 0 && (
          <>
            <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
              {t("forum.popular")}
            </Text>
            <View className="rounded-2xl border border-border bg-surface px-4 py-1">
              {data.popular.map((topic, index) => (
                <Pressable
                  key={topic.id}
                  accessibilityRole="button"
                  onPress={() =>
                    router.push({ pathname: "/forum/[id]", params: { id: topic.id } })
                  }
                  className={`flex-row items-center gap-3 py-2.5 active:opacity-80 ${index < data.popular.length - 1 ? "border-b border-surface-muted" : ""}`}
                >
                  <View className="h-9 w-9 items-center justify-center rounded-[10px] bg-surface-muted">
                    <Icon name="message" size={18} />
                  </View>
                  <View className="flex-1">
                    <Text className="font-body-bold text-base leading-[22px] text-ink">
                      {topic.title}
                    </Text>
                    <Text className="font-body text-sm text-text-secondary">
                      {t(`forum.shortSections.${topic.section}`)} ·{" "}
                      {t("forum.replyCount", { value: topic.replies })}
                    </Text>
                  </View>
                  <Icon name="forward" size={20} color="#4d5b54" />
                </Pressable>
              ))}
            </View>
          </>
        )}
      </View>
    </Screen>
  );
}
