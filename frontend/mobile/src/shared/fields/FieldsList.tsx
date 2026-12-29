import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Pressable, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useFindFieldsInfiniteQuery, type FieldFilters } from "@/shared/api/fieldsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useToday } from "@/shared/lib/useToday";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { FieldCard } from "./FieldCard";
import { FilterBar } from "./FilterBar";
import { NextMatchCard } from "./NextMatchCard";

interface Props {
  params: FieldFilters;
  onOpenMap: () => void;
}

export function FieldsList({ params, onOpenMap }: Props) {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const today = useToday();
  const fields = useFindFieldsInfiniteQuery(params, { refetchOnMountOrArgChange: 30 });

  // After an error the fields of the previous filters must not stay on the screen.
  const data = fields.isError ? fields.currentData : fields.data;
  const items = data?.pages.flatMap((page) => page.items) ?? [];

  return (
    <FlatList
      className="flex-1 bg-background"
      contentContainerStyle={{ gap: 16, padding: 20, paddingTop: top + 10 }}
      keyboardShouldPersistTaps="handled"
      data={items}
      keyExtractor={(field) => field.id}
      renderItem={({ item }) => <FieldCard field={item} from={params.from} />}
      onEndReached={() => {
        if (fields.hasNextPage && !fields.isFetching && !fields.isError) fields.fetchNextPage();
      }}
      refreshing={fields.isFetching && !fields.isLoading && !fields.isFetchingNextPage}
      onRefresh={fields.refetch}
      ListHeaderComponent={
        <View className="gap-4">
          <View className="flex-row items-center justify-between">
            <Text className="font-heading text-[32px] leading-[44px] text-ink">
              {t("fields.title")}
            </Text>
            <Pressable
              accessibilityRole="button"
              accessibilityLabel={t("fields.showMap")}
              onPress={onOpenMap}
              className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface"
            >
              <Icon name="map" />
            </Pressable>
          </View>
          <NextMatchCard />
          <FilterBar />
        </View>
      }
      ListEmptyComponent={
        fields.isSuccess ? (
          <Text className="py-10 text-center font-body text-base text-text-secondary">
            {t(params.date === today ? "fields.emptyToday" : "fields.empty")}
          </Text>
        ) : undefined
      }
      ListFooterComponent={
        fields.isError ? (
          <View className="gap-3">
            <ErrorText error={fields.error} />
            <Button title={t("common.retry")} onPress={fields.refetch} />
          </View>
        ) : fields.isLoading || fields.isFetchingNextPage ? (
          <ActivityIndicator color="#187a41" className="py-6" />
        ) : undefined
      }
    />
  );
}
