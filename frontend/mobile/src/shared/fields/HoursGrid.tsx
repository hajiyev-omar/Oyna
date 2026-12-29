import { useTranslation } from "react-i18next";
import { Text, useWindowDimensions, View } from "react-native";
import type { HourSlot } from "@/shared/api/fieldsApi";
import { formatPrice } from "@/shared/lib/format";
import { mainHours } from "./NearestHours";

export function HoursGrid({ hours }: { hours: HourSlot[] }) {
  const { t } = useTranslation();
  const { width: screenWidth } = useWindowDimensions();
  // Four in a row, with 20 at the sides and 8 between them.
  const width = Math.floor((screenWidth - 40 - 24) / 4);

  return (
    <View className="flex-row flex-wrap gap-2">
      {mainHours(hours).map((hour) => {
        const isFree = hour.status === "Free";
        const text = isFree
          ? `${formatPrice(hour.priceMinor, hour.priceMinor)} AZN`
          : t("fields.taken");
        return (
          <View
            key={hour.startsAt}
            accessible
            accessibilityLabel={`${hour.time}, ${text}`}
            style={{ width }}
            className={`h-11 items-center justify-center rounded-[10px] ${isFree ? "bg-brand-soft" : "bg-surface-muted"}`}
          >
            <Text
              className={`text-sm leading-[18px] ${isFree ? "font-body-bold text-brand-pressed" : "font-body text-text-secondary line-through"}`}
            >
              {hour.time}
            </Text>
            <Text
              className={`font-body text-[11px] leading-[14px] ${isFree ? "text-brand-pressed" : "text-text-secondary"}`}
            >
              {text}
            </Text>
          </View>
        );
      })}
    </View>
  );
}
