import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { HourSlot } from "@/shared/api/fieldsApi";

interface Props {
  hours: HourSlot[];
  // The start of the time filter.
  from?: string;
  count: number;
}

export function NearestHours({ hours, from, count }: Props) {
  return (
    <View className="flex-row gap-2">
      {nearestHours(hours, from, count).map((hour) => (
        <Hour key={hour.startsAt} hour={hour} />
      ))}
    </View>
  );
}

function Hour({ hour }: { hour: HourSlot }) {
  const { t } = useTranslation();
  const isFree = hour.status === "Free";

  return (
    <View
      accessible
      accessibilityLabel={`${hour.time}, ${t(isFree ? "fields.free" : "fields.taken")}`}
      className={`h-9 w-16 shrink items-center justify-center rounded-[10px] ${isFree ? "bg-brand-soft" : "bg-surface-muted"}`}
    >
      <Text
        className={`text-sm ${isFree ? "font-body-bold text-brand-pressed" : "font-body text-text-secondary line-through"}`}
      >
        {hour.time}
      </Text>
    </View>
  );
}

const isFree = (hour: HourSlot) => hour.status === "Free";

// Half hours are used only when no whole hour is free.
export function mainHours(hours: HourSlot[]) {
  const wholeHours = hours.filter((hour) => hour.time.endsWith(":00"));
  return wholeHours.some(isFree) || !hours.some(isFree) ? wholeHours : hours;
}

// A few hours starting with the first free one after the time of the filter.
function nearestHours(allHours: HourSlot[], from: string | undefined, count: number) {
  const start = allHours.findIndex((hour) => hour.time === from);
  const list = mainHours(allHours.slice(Math.max(start, 0)));
  const first = Math.max(list.findIndex(isFree), 0);
  return list.slice(first, first + count);
}
