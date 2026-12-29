import { useTranslation } from "react-i18next";
import { FlatList, Pressable, Text, useWindowDimensions } from "react-native";
import { addDays, dayName, formatDay } from "@/shared/lib/format";

const GAP = 6;
const PADDING = 20;

interface Props {
  today: string;
  value: string;
  onChange: (day: string) => void;
}

// A week fits on the screen, the other days are scrolled to the side.
export function DayStrip({ today, value, onChange }: Props) {
  const { t } = useTranslation();
  const { width: screenWidth } = useWindowDimensions();
  const width = (screenWidth - PADDING * 2 - GAP * 6) / 7;
  const days = Array.from({ length: 60 }, (_, index) => addDays(today, index));

  return (
    <FlatList
      horizontal
      showsHorizontalScrollIndicator={false}
      className="-mx-5 flex-grow-0"
      contentContainerStyle={{ gap: GAP, paddingHorizontal: PADDING }}
      data={days}
      keyExtractor={(day) => day}
      extraData={value}
      // A day of the first week needs no scrolling.
      initialScrollIndex={days.indexOf(value) < 7 ? 0 : days.indexOf(value)}
      getItemLayout={(_, index) => ({ length: width, offset: (width + GAP) * index, index })}
      renderItem={({ item: day }) => {
        const isSelected = day === value;
        return (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={`${t(`days.${dayName(day)}`)}, ${formatDay(day)}`}
            accessibilityState={{ selected: isSelected }}
            onPress={() => onChange(day)}
            style={{ width }}
            className={`h-[52px] items-center justify-center rounded-xl border ${isSelected ? "border-ink bg-ink" : "border-border bg-surface"}`}
          >
            <Text
              className={`font-body text-xs ${isSelected ? "text-surface" : "text-text-secondary"}`}
            >
              {t(`shortDays.${dayName(day)}`)}
            </Text>
            <Text
              className={`font-body-bold text-base ${isSelected ? "text-surface" : "text-ink"}`}
            >
              {Number(day.slice(8))}
            </Text>
          </Pressable>
        );
      }}
    />
  );
}
