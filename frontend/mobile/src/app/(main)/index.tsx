import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useDispatch } from "react-redux";
import { useFindFieldsInfiniteQuery } from "@/shared/api/fieldsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { FieldCard } from "@/shared/fields/FieldCard";
import {
  currentDate,
  filtersChanged,
  MAX_PRICE,
  toParams,
  useFilters,
  type Filters,
} from "@/shared/fields/filtersSlice";
import { NextMatchCard } from "@/shared/fields/NextMatchCard";
import { useDebounced } from "@/shared/lib/useDebounced";
import { useLocation } from "@/shared/lib/useLocation";
import { useToday } from "@/shared/lib/useToday";
import { Button } from "@/shared/ui/Button";
import { Chip } from "@/shared/ui/Chip";
import { Icon } from "@/shared/ui/Icon";

export default function FieldsScreen() {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const today = useToday();
  const location = useLocation();
  const dispatch = useDispatch();
  const filters = useFilters();
  const search = useDebounced(filters.search);

  const isToday = currentDate(filters, today) === today;
  const is5x5 = filters.format === "5x5";
  const isIndoor = filters.indoor === true;

  // These have no chip here, so only the color of the "Filter" chip shows them.
  const hasOtherFilters =
    (filters.date && !isToday) ||
    (filters.date && (filters.from || filters.to)) ||
    (filters.format && !is5x5) ||
    filters.indoor === false ||
    filters.priceFrom > 0 ||
    filters.priceTo < MAX_PRICE ||
    filters.amenities.length > 0;

  const fields = useFindFieldsInfiniteQuery(
    { ...location, ...toParams({ ...filters, search }, today) },
    { refetchOnMountOrArgChange: 30 },
  );

  const change = (changes: Partial<Filters>) => dispatch(filtersChanged(changes));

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
      renderItem={({ item }) => <FieldCard field={item} from={filters.from} />}
      onEndReached={() => {
        if (fields.hasNextPage && !fields.isFetching && !fields.isError) fields.fetchNextPage();
      }}
      refreshing={fields.isFetching && !fields.isLoading && !fields.isFetchingNextPage}
      onRefresh={fields.refetch}
      ListHeaderComponent={
        <View className="gap-4">
          <Text className="font-heading text-[32px] leading-[44px] text-ink">
            {t("fields.title")}
          </Text>
          <NextMatchCard />
          <View className="h-12 flex-row items-center gap-2.5 rounded-xl border border-border bg-surface px-3.5">
            <Icon name="search" size={20} color="#4d5b54" />
            <TextInput
              accessibilityLabel={t("fields.search")}
              placeholder={t("fields.search")}
              placeholderTextColor="#4d5b54"
              autoCorrect={false}
              returnKeyType="search"
              maxLength={100}
              value={filters.search}
              onChangeText={(text) => change({ search: text })}
              className="h-full flex-1 font-body text-[16px] text-ink"
            />
          </View>
          <View className="flex-row flex-wrap gap-2">
            <Chip
              title={t("fields.today")}
              selected={isToday}
              onPress={() => change({ date: isToday ? null : today })}
            />
            <Chip
              title="5×5"
              selected={is5x5}
              onPress={() => change({ format: is5x5 ? null : "5x5" })}
            />
            <Chip
              title={t("fields.indoor")}
              selected={isIndoor}
              onPress={() => change({ indoor: isIndoor ? null : true })}
            />
            <Chip
              icon="filter"
              title={t("filters.open")}
              selected={!!hasOtherFilters}
              onPress={() => router.push("/filters")}
            />
          </View>
        </View>
      }
      ListEmptyComponent={
        fields.isSuccess ? (
          <Text className="py-10 text-center font-body text-base text-text-secondary">
            {t(isToday ? "fields.emptyToday" : "fields.empty")}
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
