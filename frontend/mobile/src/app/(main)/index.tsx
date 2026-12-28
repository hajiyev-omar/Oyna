import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Text, TextInput, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useFindFieldsInfiniteQuery } from "@/shared/api/fieldsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { FieldCard } from "@/shared/fields/FieldCard";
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
  const [search, setSearch] = useState("");
  const [onlyToday, setOnlyToday] = useState(true);
  const [only5x5, setOnly5x5] = useState(false);
  const [onlyIndoor, setOnlyIndoor] = useState(false);
  const debouncedSearch = useDebounced(search.trim());

  const fields = useFindFieldsInfiniteQuery(
    {
      ...location,
      search: debouncedSearch || undefined,
      date: onlyToday ? today : undefined,
      format: only5x5 ? "5x5" : undefined,
      indoor: onlyIndoor || undefined,
    },
    { refetchOnMountOrArgChange: 30 },
  );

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
      renderItem={({ item }) => <FieldCard field={item} />}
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
              value={search}
              onChangeText={setSearch}
              className="h-full flex-1 font-body text-[16px] text-ink"
            />
          </View>
          <View className="flex-row flex-wrap gap-2">
            <Chip
              title={t("fields.today")}
              selected={onlyToday}
              onPress={() => setOnlyToday(!onlyToday)}
            />
            <Chip title="5×5" selected={only5x5} onPress={() => setOnly5x5(!only5x5)} />
            <Chip
              title={t("fields.indoor")}
              selected={onlyIndoor}
              onPress={() => setOnlyIndoor(!onlyIndoor)}
            />
          </View>
        </View>
      }
      ListEmptyComponent={
        fields.isSuccess ? (
          <Text className="py-10 text-center font-body text-base text-text-secondary">
            {t(onlyToday ? "fields.emptyToday" : "fields.empty")}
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
