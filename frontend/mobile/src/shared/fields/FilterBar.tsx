import { router } from "expo-router";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { TextInput, View } from "react-native";
import { useDispatch } from "react-redux";
import { useToday } from "@/shared/lib/useToday";
import { Chip } from "@/shared/ui/Chip";
import { Icon } from "@/shared/ui/Icon";
import { currentDate, filtersChanged, MAX_PRICE, useFilters, type Filters } from "./filtersSlice";

// The search and the quick filters, the same for the list and the map.
export function FilterBar({ children }: { children?: ReactNode }) {
  const { t } = useTranslation();
  const dispatch = useDispatch();
  const today = useToday();
  const filters = useFilters();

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

  const change = (changes: Partial<Filters>) => dispatch(filtersChanged(changes));

  return (
    <View className="gap-3" style={{ pointerEvents: "box-none" }}>
      <View className="flex-row gap-2">
        <View className="h-12 flex-1 flex-row items-center gap-2.5 rounded-xl border border-border bg-surface px-3.5">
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
        {children}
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
  );
}
