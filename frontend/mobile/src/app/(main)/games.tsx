import { router, useFocusEffect } from "expo-router";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Pressable, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { formats, type FieldFormat } from "@/shared/api/fieldsApi";
import { useGetOpenMatchesInfiniteQuery } from "@/shared/api/matchesApi";
import { positions, type ProfileForm } from "@/shared/api/profileApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useLocation } from "@/shared/lib/useLocation";
import { useToday } from "@/shared/lib/useToday";
import { OpenMatchCard } from "@/shared/matches/OpenMatchCard";
import { Button } from "@/shared/ui/Button";
import { Chip } from "@/shared/ui/Chip";
import { Icon } from "@/shared/ui/Icon";
import { Segments } from "@/shared/ui/Segments";
import { Sheet } from "@/shared/ui/Sheet";

interface GameFilters {
  isToday: boolean;
  isMyLevel: boolean;
  isNear: boolean;
  format: FieldFormat | null;
  position: ProfileForm["position"] | null;
}

const emptyFilters: GameFilters = {
  isToday: false,
  isMyLevel: false,
  isNear: false,
  format: null,
  position: null,
};

const NEAR_KM = 3;

export default function GamesScreen() {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const { user } = useAuth();
  const today = useToday();
  const location = useLocation();
  const [filters, setFilters] = useState(emptyFilters);
  const [isSheetOpen, setIsSheetOpen] = useState(false);

  const change = (changes: Partial<GameFilters>) => setFilters({ ...filters, ...changes });
  const isFiltered = Object.values(filters).some(Boolean);
  const hasOtherFilters = !!filters.format || !!filters.position;

  const matches = useGetOpenMatchesInfiniteQuery(
    {
      userId: user?.id ?? "",
      ...location,
      date: filters.isToday ? today : undefined,
      myLevel: filters.isMyLevel || undefined,
      maxKm: filters.isNear && location ? NEAR_KM : undefined,
      format: filters.format ?? undefined,
      position: filters.position ?? undefined,
    },
    { skip: !user },
  );

  // The tab stays open in the background, and places are taken quickly.
  const { refetch } = matches;
  const hasUser = !!user;
  useFocusEffect(
    useCallback(() => {
      if (hasUser) refetch();
    }, [hasUser, refetch]),
  );

  // After an error the matches of the previous filters must not stay on the screen.
  const data = matches.isError ? matches.currentData : matches.data;
  const items = data?.pages.flatMap((page) => page.items) ?? [];

  return (
    <>
      <FlatList
        className="flex-1 bg-background"
        contentContainerStyle={{ gap: 12, padding: 20, paddingTop: top + 10 }}
        data={items}
        keyExtractor={(match) => match.id}
        renderItem={({ item }) => <OpenMatchCard match={item} />}
        onEndReached={() => {
          if (matches.hasNextPage && !matches.isFetching && !matches.isError) {
            matches.fetchNextPage();
          }
        }}
        refreshing={matches.isFetching && !matches.isLoading && !matches.isFetchingNextPage}
        onRefresh={refetch}
        ListHeaderComponent={
          <View className="gap-3">
            <View className="flex-row items-center justify-between">
              <Text
                accessibilityRole="header"
                className="font-heading text-[32px] leading-[44px] text-ink"
              >
                {t("games.title")}
              </Text>
              <Pressable
                accessibilityRole="button"
                accessibilityLabel={t("filters.open")}
                accessibilityState={{ selected: hasOtherFilters }}
                onPress={() => setIsSheetOpen(true)}
                className={`h-11 w-11 items-center justify-center rounded-full border active:opacity-80 ${hasOtherFilters ? "border-ink bg-ink" : "border-border bg-surface"}`}
              >
                <Icon name="filter" color={hasOtherFilters ? "#fcfdfb" : "#0f2a1f"} />
              </Pressable>
            </View>
            <View className="flex-row flex-wrap gap-2">
              <Chip
                title={t("fields.today")}
                selected={filters.isToday}
                onPress={() => change({ isToday: !filters.isToday })}
              />
              <Chip
                title={t("games.myLevel")}
                selected={filters.isMyLevel}
                onPress={() => change({ isMyLevel: !filters.isMyLevel })}
              />
              {location && (
                <Chip
                  title={`≤ ${t("fields.km", { value: NEAR_KM })}`}
                  selected={filters.isNear}
                  onPress={() => change({ isNear: !filters.isNear })}
                />
              )}
            </View>
            <Pressable
              accessibilityRole="button"
              onPress={() => router.push("/invite-code")}
              className="h-11 flex-row items-center gap-2 self-start active:opacity-80"
            >
              <Icon name="link" size={20} color="#187a41" />
              <Text className="font-body-bold text-sm text-brand">{t("games.haveCode")}</Text>
            </Pressable>
          </View>
        }
        ListEmptyComponent={
          matches.isSuccess ? (
            <Text className="py-10 text-center font-body text-base text-text-secondary">
              {t(isFiltered ? "games.emptyFiltered" : "games.empty")}
            </Text>
          ) : undefined
        }
        ListFooterComponent={
          matches.isError ? (
            <View className="gap-3">
              <ErrorText error={matches.error} />
              <Button title={t("common.retry")} onPress={refetch} />
            </View>
          ) : matches.isLoading || matches.isFetchingNextPage ? (
            <ActivityIndicator color="#187a41" className="py-6" />
          ) : undefined
        }
      />

      <Sheet isOpen={isSheetOpen} onClose={() => setIsSheetOpen(false)}>
        <View className="gap-4 pb-2">
          <View className="flex-row items-center justify-between">
            <Text accessibilityRole="header" className="font-heading text-2xl leading-8 text-ink">
              {t("filters.title")}
            </Text>
            <Pressable
              accessibilityRole="button"
              onPress={() => change({ format: null, position: null })}
              className="h-11 justify-center"
            >
              <Text className="font-body-bold text-sm text-brand">{t("filters.reset")}</Text>
            </Pressable>
          </View>
          <View className="gap-2">
            <Text className="font-body-bold text-sm text-ink">{t("filters.format")}</Text>
            <Segments
              options={formats.map((format) => ({
                value: format,
                title: format.replace("x", "×"),
              }))}
              value={filters.format}
              // The second press on the same format takes it away.
              onChange={(format) => change({ format: format === filters.format ? null : format })}
            />
          </View>
          <View className="gap-2">
            <Text className="font-body-bold text-sm text-ink">{t("games.myPosition")}</Text>
            <View className="flex-row flex-wrap gap-2">
              {positions.map((position) => (
                <Chip
                  key={position}
                  title={t(`profile.positions.${position}`)}
                  selected={position === filters.position}
                  onPress={() =>
                    change({ position: position === filters.position ? null : position })
                  }
                />
              ))}
            </View>
          </View>
        </View>
      </Sheet>
    </>
  );
}
