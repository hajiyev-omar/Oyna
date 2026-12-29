import { useTranslation } from "react-i18next";
import { Pressable, Text, useWindowDimensions, View } from "react-native";
import type { HourSlot } from "@/shared/api/fieldsApi";
import { formatPrice } from "@/shared/lib/format";
import { mainHours } from "./NearestHours";

interface Props {
  hours: HourSlot[];
  chosen?: HourSlot;
  onChoose: (hour: HourSlot) => void;
}

export function HoursGrid({ hours, chosen, onChoose }: Props) {
  const { t } = useTranslation();
  const { width: screenWidth } = useWindowDimensions();
  // Four in a row, with 20 at the sides and 8 between them.
  const width = Math.floor((screenWidth - 40 - 24) / 4);

  return (
    <View className="flex-row flex-wrap gap-2">
      {mainHours(hours).map((hour) => {
        const isFree = hour.status === "Free";
        const isChosen = hour === chosen;
        const color = isChosen
          ? "text-white"
          : isFree
            ? "text-brand-pressed"
            : "text-text-secondary";
        const text = isFree
          ? `${formatPrice(hour.priceMinor, hour.priceMinor)} AZN`
          : t("fields.taken");
        return (
          <Pressable
            key={hour.startsAt}
            accessibilityRole="button"
            accessibilityState={{ selected: isChosen, disabled: !isFree }}
            disabled={!isFree}
            onPress={() => onChoose(hour)}
            accessibilityLabel={`${hour.time}, ${text}`}
            style={{ width }}
            className={`h-11 items-center justify-center rounded-[10px] ${isChosen ? "bg-brand" : isFree ? "bg-brand-soft" : "bg-surface-muted"}`}
          >
            <Text
              className={`text-sm leading-[18px] ${color} ${isFree ? "font-body-bold" : "font-body line-through"}`}
            >
              {hour.time}
            </Text>
            <Text className={`font-body text-[11px] leading-[14px] ${color}`}>{text}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}
