import { router } from "expo-router";
import { useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useDispatch } from "react-redux";
import { amenities, formats, useGetFieldCountQuery, type Amenity } from "@/shared/api/fieldsApi";
import {
  currentDate,
  emptyFilters,
  filtersChanged,
  MAX_PRICE,
  toParams,
  useFilters,
  type Filters,
} from "@/shared/fields/filtersSlice";
import { addDays, dayName, formatDay } from "@/shared/lib/format";
import { useDebounced } from "@/shared/lib/useDebounced";
import { useToday } from "@/shared/lib/useToday";
import { Button } from "@/shared/ui/Button";
import { Chip } from "@/shared/ui/Chip";
import { Icon } from "@/shared/ui/Icon";
import { OptionList } from "@/shared/ui/OptionList";
import { RangeSlider } from "@/shared/ui/RangeSlider";
import { Screen } from "@/shared/ui/Screen";
import { Segments } from "@/shared/ui/Segments";
import { Select } from "@/shared/ui/Select";

// From 06:00 to 06:00 of the next day.
const hours = [
  ...Array.from({ length: 19 }, (_, index) => `${String(index + 6).padStart(2, "0")}:00`),
  ...["01:00", "02:00", "03:00", "04:00", "05:00", "06:00"],
];
const startHours = hours.slice(0, 18);

export default function FiltersScreen() {
  const { t } = useTranslation();
  const dispatch = useDispatch();
  const today = useToday();
  const saved = useFilters();
  // The list changes only after the button is pressed.
  const [filters, setFilters] = useState(saved);
  const [isDateOpen, setIsDateOpen] = useState(false);

  const debounced = useDebounced(filters);
  const { currentData: count } = useGetFieldCountQuery(toParams(debounced, today));
  const isCounted = count !== undefined && debounced === filters;

  const date = currentDate(filters, today);
  const tomorrow = addDays(today, 1);
  const days = Array.from({ length: 60 }, (_, index) => addDays(today, index));
  // The nearest Sunday that is not today or tomorrow.
  const sunday = days.slice(2).find((day) => dayName(day) === "Sunday")!;
  const isOtherDate = date !== null && ![today, tomorrow, sunday].includes(date);

  const endHours = filters.from
    ? hours.slice(startHours.indexOf(filters.from) + 1)
    : hours.slice(1);

  function change(changes: Partial<Filters>) {
    setFilters({ ...filters, ...changes });
  }

  function changeStart(from: string) {
    // The end must stay after the start.
    const isEndLater = hours.lastIndexOf(filters.to) > hours.indexOf(from);
    change({ from, to: isEndLater ? filters.to : "" });
  }

  function toggleAmenity(amenity: Amenity) {
    change({
      amenities: filters.amenities.includes(amenity)
        ? filters.amenities.filter((item) => item !== amenity)
        : [...filters.amenities, amenity],
    });
  }

  function apply() {
    dispatch(filtersChanged(filters));
    router.back();
  }

  const dateChip = (title: string, day: string) => (
    <Chip
      title={title}
      selected={date === day}
      onPress={() => change({ date: date === day ? null : day })}
    />
  );

  return (
    <Screen
      footer={
        <Button
          title={isCounted ? t("filters.showCount", { value: count }) : t("filters.show")}
          onPress={apply}
        />
      }
    >
      <View className="mb-4 flex-row items-center gap-3">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("common.close")}
          onPress={() => router.back()}
          className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface"
        >
          <Icon name="close" />
        </Pressable>
        <Text className="flex-1 font-heading text-2xl text-ink">{t("filters.title")}</Text>
        <Pressable
          accessibilityRole="button"
          onPress={() => setFilters({ ...emptyFilters, search: filters.search })}
          className="h-11 justify-center"
        >
          <Text className="font-body-bold text-sm text-brand">{t("filters.reset")}</Text>
        </Pressable>
      </View>

      <View className="gap-[18px]">
        <Section title={t("filters.date")}>
          <View className="flex-row flex-wrap gap-2">
            {dateChip(t("fields.today"), today)}
            {dateChip(t("fields.tomorrow"), tomorrow)}
            {dateChip(t("days.Sunday"), sunday)}
            <Chip
              icon="calendar"
              title={isOtherDate ? formatDay(date) : t("filters.date")}
              selected={isOtherDate}
              onPress={() => setIsDateOpen(true)}
            />
          </View>
          <OptionList
            isOpen={isDateOpen}
            options={days}
            value={date ?? ""}
            getLabel={(day) => `${t(`days.${dayName(day)}`)}, ${formatDay(day)}`}
            onChange={(day) => change({ date: day })}
            onClose={() => setIsDateOpen(false)}
          />
        </Section>

        {date && (
          <Section title={t("filters.time")}>
            <View className="flex-row items-center gap-2.5">
              <View className="flex-1">
                <Select
                  label={t("filters.from")}
                  placeholder={t("filters.anyTime")}
                  options={["", ...startHours]}
                  value={filters.from}
                  onChange={changeStart}
                />
              </View>
              <Text className="font-body text-base text-text-secondary">—</Text>
              <View className="flex-1">
                <Select
                  label={t("filters.to")}
                  placeholder={t("filters.anyTime")}
                  options={["", ...endHours]}
                  value={filters.to}
                  onChange={(to) => change({ to })}
                />
              </View>
            </View>
          </Section>
        )}

        <Section title={t("filters.format")}>
          <Segments
            options={formats.map((format) => ({ value: format, title: format.replace("x", "×") }))}
            value={filters.format}
            // The second press on the same format takes it away.
            onChange={(format) => change({ format: format === filters.format ? null : format })}
          />
        </Section>

        <Section title={t("filters.kind")}>
          <Segments
            options={[
              { value: null, title: t("filters.all") },
              { value: true, title: t("fields.indoor") },
              { value: false, title: t("filters.outdoor") },
            ]}
            value={filters.indoor}
            onChange={(indoor) => change({ indoor })}
          />
        </Section>

        <Section
          title={t("filters.price")}
          value={`${filters.priceFrom} – ${filters.priceTo}${filters.priceTo === MAX_PRICE ? "+" : ""} AZN`}
        >
          <RangeSlider
            label={t("filters.price")}
            max={MAX_PRICE}
            step={5}
            from={filters.priceFrom}
            to={filters.priceTo}
            onChange={(priceFrom, priceTo) => change({ priceFrom, priceTo })}
          />
        </Section>

        <Section title={t("filters.amenities")}>
          <View className="flex-row flex-wrap gap-2">
            {amenities.map((amenity) => (
              <Chip
                key={amenity}
                title={t(`amenities.${amenity}`)}
                selected={filters.amenities.includes(amenity)}
                onPress={() => toggleAmenity(amenity)}
              />
            ))}
          </View>
        </Section>
      </View>
    </Screen>
  );
}

interface SectionProps {
  title: string;
  value?: string;
  children: ReactNode;
}

function Section({ title, value, children }: SectionProps) {
  return (
    <View className="gap-2">
      <View className="flex-row justify-between">
        <Text className="font-body-bold text-sm text-ink">{title}</Text>
        {value && <Text className="font-body-bold text-sm text-ink">{value}</Text>}
      </View>
      {children}
    </View>
  );
}
