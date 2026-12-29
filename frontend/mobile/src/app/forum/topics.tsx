import { router, useFocusEffect, useLocalSearchParams } from "expo-router";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Pressable, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useGetTopicsInfiniteQuery, type Section, type TopicCard } from "@/shared/api/forumApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { NewTopicButton } from "@/shared/forum/NewTopicButton";
import { useForumText } from "@/shared/forum/useForumText";
import { Button } from "@/shared/ui/Button";
import { Icon, type IconName } from "@/shared/ui/Icon";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Segments } from "@/shared/ui/Segments";

// M-39
export default function TopicsScreen() {
  const { section } = useLocalSearchParams<{ section: Section }>();
  const { t } = useTranslation();
  const { top, bottom } = useSafeAreaInsets();
  const [sort, setSort] = useState<"New" | "Popular">("New");
  const query = useGetTopicsInfiniteQuery({ section, sort });
  // Not the list of the tab before.
  const pages = query.currentData?.pages;
  const items = pages?.flatMap((page) => page.items);
  const { refetch } = query;

  // A new topic, replies and likes come while the screen is in the background.
  const refresh = useCallback(() => {
    refetch();
  }, [refetch]);
  useFocusEffect(refresh);

  const subtitle = [t(`forum.shortSections.${section}`)];
  if (pages) subtitle.push(t("forum.topicCount", { value: pages[0].total }));

  return (
    <FlatList
      className="flex-1 bg-background"
      contentContainerStyle={{ padding: 20, paddingTop: top + 16, paddingBottom: bottom + 16 }}
      data={items ?? []}
      keyExtractor={(item) => item.id}
      renderItem={({ item, index }) => (
        <TopicRow item={item} isFirst={index === 0} isLast={index === (items?.length ?? 0) - 1} />
      )}
      onEndReached={() => {
        if (query.hasNextPage && !query.isFetching && !query.isError) query.fetchNextPage();
      }}
      refreshing={false}
      onRefresh={refresh}
      ListHeaderComponent={
        <View className="pb-3">
          <ScreenHeader title={t(`forum.headings.${section}`)} subtitle={subtitle.join(" · ")}>
            <NewTopicButton section={section} />
          </ScreenHeader>
          <Segments
            options={[
              { value: "New", title: t("forum.new") },
              { value: "Popular", title: t("forum.popular") },
            ]}
            value={sort}
            onChange={setSort}
          />
        </View>
      }
      ListEmptyComponent={
        items ? (
          <Text className="py-6 text-center font-body text-base text-text-secondary">
            {t("forum.empty")}
          </Text>
        ) : undefined
      }
      ListFooterComponent={
        query.error ? (
          <View className="gap-3 pt-3">
            <ErrorText error={query.error} />
            <Button title={t("common.retry")} onPress={refresh} />
          </View>
        ) : !items || query.isFetchingNextPage ? (
          <ActivityIndicator color="#187a41" className="py-6" />
        ) : undefined
      }
    />
  );
}

interface RowProps {
  item: TopicCard;
  isFirst: boolean;
  isLast: boolean;
}

// All rows together look like one card.
function TopicRow({ item, isFirst, isLast }: RowProps) {
  const { t } = useTranslation();
  const text = useForumText();
  const details = [text.author(item), text.authorDetails(item)];
  if (!item.isOfficial) details.push(text.time(item.createdAt));

  return (
    <View
      className={`border-x border-border bg-surface px-4 ${isFirst ? "rounded-t-2xl border-t pt-1" : ""} ${isLast ? "rounded-b-2xl border-b pb-1" : ""}`}
    >
      <Pressable
        accessibilityRole="button"
        onPress={() => router.push({ pathname: "/forum/[id]", params: { id: item.id } })}
        className={`gap-1.5 py-3.5 active:opacity-80 ${isLast ? "" : "border-b border-surface-muted"}`}
      >
        <View className="flex-row items-start justify-between gap-2">
          <Text className="flex-1 font-body-bold text-base leading-[22px] text-ink">
            {item.title}
          </Text>
          {item.isPinned && (
            <View className="h-[22px] justify-center rounded-lg bg-surface-muted px-2.5">
              <Text className="font-body-bold text-xs text-text-secondary">
                {t("forum.pinned")}
              </Text>
            </View>
          )}
        </View>
        <View className="flex-row items-center gap-3">
          <Text numberOfLines={1} className="flex-1 font-body text-[13px] text-text-secondary">
            {details.filter(Boolean).join(" · ")}
          </Text>
          <Count icon="message" label={t("forum.replyCount", { value: item.replies })}>
            {item.replies}
          </Count>
          <Count icon="heart" label={`${t("forum.like")}: ${item.likes}`}>
            {item.likes}
          </Count>
        </View>
      </Pressable>
    </View>
  );
}

function Count({ icon, label, children }: { icon: IconName; label: string; children: number }) {
  return (
    <View accessible accessibilityLabel={label} className="flex-row items-center gap-1">
      <Icon name={icon} size={16} color="#4d5b54" />
      <Text className="font-body text-[13px] text-text-secondary">{children}</Text>
    </View>
  );
}
