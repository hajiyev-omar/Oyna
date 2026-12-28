import { useTranslation } from "react-i18next";
import { Image, Text, View } from "react-native";
import { fieldPhotoUrl, type FoundField, type HourSlot } from "@/shared/api/fieldsApi";
import { formatKm, formatPrice } from "@/shared/lib/format";
import { Pitch } from "./Pitch";

interface Props {
  field: FoundField;
  // The start of the time filter, empty when there is none.
  from: string;
}

export function FieldCard({ field, from }: Props) {
  const { t, i18n } = useTranslation();
  const [photoId] = field.photoIds;

  const details = [
    field.format.replace("x", "×"),
    t(field.indoor ? "fields.isIndoor" : "fields.isOutdoor"),
    t("fields.perHour", { price: formatPrice(field.priceFromMinor, field.priceToMinor) }),
  ];

  return (
    <View className="overflow-hidden rounded-2xl border border-border bg-surface">
      <View className={`h-[88px] ${field.indoor ? "bg-brand" : "bg-[#2f6b4a]"}`}>
        {photoId ? (
          <Image source={{ uri: fieldPhotoUrl(photoId) }} className="h-full w-full" />
        ) : (
          <Pitch />
        )}
        {field.distanceMeters !== null && (
          <View className="absolute left-2.5 top-2.5 h-[26px] justify-center rounded-lg bg-surface px-2.5">
            <Text className="font-body-bold text-xs text-ink">
              {t("fields.km", { value: formatKm(field.distanceMeters, i18n.language) })}
            </Text>
          </View>
        )}
      </View>
      <View className="gap-0.5 p-4 pt-3">
        <Text className="font-body-bold text-base text-ink">
          {field.complex.name} · {field.name}
        </Text>
        <Text className="font-body text-sm text-text-secondary">{details.join(" · ")}</Text>
        {field.hours && (
          <View className="mt-2.5 flex-row gap-2">
            {nearestHours(field.hours, from).map((hour) => (
              <Hour key={hour.startsAt} hour={hour} />
            ))}
          </View>
        )}
      </View>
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
      className={`h-9 w-16 items-center justify-center rounded-[10px] ${isFree ? "bg-brand-soft" : "bg-surface-muted"}`}
    >
      <Text
        className={`text-sm ${isFree ? "font-body-bold text-brand-pressed" : "font-body text-text-secondary line-through"}`}
      >
        {hour.time}
      </Text>
    </View>
  );
}

// Three hours starting with the first free one after the time of the filter.
// Half hours are used only when no whole hour is free.
function nearestHours(allHours: HourSlot[], from: string) {
  const start = allHours.findIndex((hour) => hour.time === from);
  const hours = allHours.slice(Math.max(start, 0));
  const isFree = (hour: HourSlot) => hour.status === "Free";
  const wholeHours = hours.filter((hour) => hour.time.endsWith(":00"));
  const list = wholeHours.some(isFree) ? wholeHours : hours;
  const first = Math.max(list.findIndex(isFree), 0);
  return list.slice(first, first + 3);
}
