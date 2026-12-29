import type { SerializedError } from "@reduxjs/toolkit";
import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import type { ReactElement } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Pressable, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatRating } from "@/shared/lib/format";
import { Button } from "@/shared/ui/Button";

interface Row {
  place: number;
  id: string;
  name: string;
  rating: number;
}

interface MyRow {
  place: number | null;
  name: string;
  title: string;
  // null for a new player
  rating: number | null;
  text: string;
}

interface Props<T extends Row> {
  // undefined while the first page is loading
  rows?: T[];
  details: (row: T) => string;
  onOpen?: (row: T) => void;
  mine?: MyRow;
  emptyText: string;
  // Small text at the bottom
  hint?: string;
  error?: FetchBaseQueryError | SerializedError;
  isLoadingMore: boolean;
  onMore: () => void;
  onRetry: () => void;
  header: ReactElement;
}

// The list is the same for players and teams. My own row always stays at the bottom.
export function RatingList<T extends Row>(props: Props<T>) {
  const { t } = useTranslation();
  const { top, bottom } = useSafeAreaInsets();
  const { rows, details, onOpen, mine, emptyText, hint, error, isLoadingMore, header } = props;
  const count = rows?.length ?? 0;

  return (
    <View className="flex-1 bg-background">
      <FlatList
        className="flex-1"
        contentContainerStyle={{ padding: 20, paddingTop: top + 16 }}
        data={rows ?? []}
        keyExtractor={(row) => row.id}
        renderItem={({ item, index }) => (
          <Pressable
            accessibilityRole={onOpen ? "button" : undefined}
            disabled={!onOpen}
            onPress={() => onOpen?.(item)}
            className={`border-x border-border bg-surface px-4 active:opacity-80 ${index === 0 ? "rounded-t-2xl border-t pt-1" : ""} ${index === count - 1 ? "rounded-b-2xl border-b pb-1" : ""}`}
          >
            <View
              className={`flex-row items-center gap-3 py-2.5 ${index === count - 1 ? "" : "border-b border-surface-muted"}`}
            >
              <View className="flex-row items-center gap-2">
                <Place value={item.place} color={item.place <= 3 ? "text-brand" : undefined} />
                <View className="h-10 w-10 items-center justify-center rounded-full bg-surface-muted">
                  <Text className="font-body-bold text-[15px] text-ink">
                    {item.name.slice(0, 1)}
                  </Text>
                </View>
              </View>
              <View className="flex-1">
                <Text className="font-body-bold text-base text-ink">{item.name}</Text>
                <Text className="font-body text-sm text-text-secondary">{details(item)}</Text>
              </View>
              <Text className="font-body-bold text-base text-ink">{formatRating(item.rating)}</Text>
            </View>
          </Pressable>
        )}
        onEndReached={props.onMore}
        ListHeaderComponent={header}
        ListEmptyComponent={
          rows ? (
            <Text className="py-6 text-center font-body text-base text-text-secondary">
              {emptyText}
            </Text>
          ) : undefined
        }
        ListFooterComponent={
          error ? (
            <View className="gap-3 pt-3">
              <ErrorText error={error} />
              <Button title={t("common.retry")} onPress={props.onRetry} />
            </View>
          ) : !rows || isLoadingMore ? (
            <ActivityIndicator color="#187a41" className="py-6" />
          ) : undefined
        }
      />
      <View className="gap-3 px-5 pt-2" style={{ paddingBottom: Math.max(bottom, 12) }}>
        {mine && (
          <View className="flex-row items-center gap-2 rounded-2xl bg-ink px-4 py-3">
            <Place value={mine.place} color="text-lime" />
            <View className="h-10 w-10 items-center justify-center rounded-full bg-night-surface">
              <Text className="font-body-bold text-[15px] text-surface">
                {mine.name.slice(0, 1)}
              </Text>
            </View>
            <View className="flex-1">
              <Text className="font-body-bold text-base text-surface">{mine.title}</Text>
              <Text className="font-body text-sm text-[#c9d6cf]">{mine.text}</Text>
            </View>
            <Text className="font-body-bold text-base text-lime">
              {mine.rating === null ? t("home.newPlayer") : formatRating(mine.rating)}
            </Text>
          </View>
        )}
        {hint && <Text className="text-center font-body text-xs text-text-secondary">{hint}</Text>}
      </View>
    </View>
  );
}

const Place = ({
  value,
  color = "text-text-secondary",
}: {
  value: number | null;
  color?: string;
}) => (
  <Text className={`min-w-7 text-center font-heading text-lg leading-7 ${color}`}>
    {value ?? "—"}
  </Text>
);
