import { useFocusEffect } from "expo-router";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useGetChampionshipsInfiniteQuery } from "@/shared/api/championshipsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { ChampionshipRow } from "@/shared/championships/ChampionshipRow";
import { Button } from "@/shared/ui/Button";
import { Chip } from "@/shared/ui/Chip";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Segments } from "@/shared/ui/Segments";

export default function ChampionshipsScreen() {
  const { user } = useAuth();
  return user && <Championships userId={user.id} />;
}

// M-42
function Championships({ userId }: { userId: string }) {
  const { t } = useTranslation();
  const { top, bottom } = useSafeAreaInsets();
  const [tab, setTab] = useState<"Active" | "Past">("Active");
  const [isSuitable, setIsSuitable] = useState(false);
  const isActive = tab === "Active";
  const query = useGetChampionshipsInfiniteQuery({
    userId,
    tab,
    // Nobody can apply to a past one.
    filter: isActive && isSuitable ? "Suitable" : "All",
  });
  // Not the list of the tab before.
  const items = query.currentData?.pages.flatMap((page) => page.items);
  const { refetch } = query;

  // The places and the dates change while the screen is in the background.
  const refresh = useCallback(() => {
    refetch();
  }, [refetch]);
  useFocusEffect(refresh);

  return (
    <FlatList
      className="flex-1 bg-background"
      contentContainerStyle={{
        padding: 20,
        paddingTop: top + 16,
        paddingBottom: bottom + 16,
        gap: 12,
      }}
      data={items ?? []}
      keyExtractor={(item) => item.id}
      renderItem={({ item, index }) => (
        <ChampionshipRow item={item} isDark={isActive && index === 0} />
      )}
      onEndReached={() => {
        if (query.hasNextPage && !query.isFetching && !query.isError) query.fetchNextPage();
      }}
      refreshing={false}
      onRefresh={refresh}
      ListHeaderComponent={
        <View className="gap-3">
          <View className="-mb-4">
            <ScreenHeader title={t("championships.title")} />
          </View>
          <Segments
            options={[
              { value: "Active", title: t("championships.active") },
              { value: "Past", title: t("championships.past") },
            ]}
            value={tab}
            onChange={setTab}
          />
          {isActive && (
            <View className="flex-row gap-2">
              <Chip
                title={t("championships.all")}
                selected={!isSuitable}
                onPress={() => setIsSuitable(false)}
              />
              <Chip
                title={t("championships.suitable")}
                selected={isSuitable}
                onPress={() => setIsSuitable(true)}
              />
            </View>
          )}
        </View>
      }
      ListEmptyComponent={
        items ? (
          <Text className="py-6 text-center font-body text-base text-text-secondary">
            {t(isActive && isSuitable ? "championships.noSuitable" : "championships.empty")}
          </Text>
        ) : undefined
      }
      ListFooterComponent={
        query.error ? (
          <View className="gap-3">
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
