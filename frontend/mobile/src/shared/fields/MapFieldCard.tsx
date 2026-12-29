import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Image, Pressable, Text, View } from "react-native";
import { fieldPhotoUrl, type FoundField } from "@/shared/api/fieldsApi";
import { formatKm, formatPrice } from "@/shared/lib/format";
import { NearestHours } from "./NearestHours";
import { Pitch } from "./Pitch";

interface Props {
  field: FoundField;
  // The start of the time filter.
  from?: string;
  width: number;
}

export function MapFieldCard({ field, from, width }: Props) {
  const { t, i18n } = useTranslation();
  const [photoId] = field.photoIds;

  const details = [
    field.format.replace("x", "×"),
    t(field.indoor ? "fields.isIndoor" : "fields.isOutdoor"),
  ];
  if (field.distanceMeters !== null) {
    details.push(t("fields.km", { value: formatKm(field.distanceMeters, i18n.language) }));
  }

  return (
    <Pressable
      accessibilityRole="button"
      onPress={() => router.push({ pathname: "/fields/[id]", params: { id: field.id } })}
      className="gap-2.5 rounded-2xl border border-border bg-surface p-3.5 active:opacity-80"
      style={{ width }}
    >
      <View className="flex-row items-center gap-3">
        <View
          className={`h-16 w-16 items-center justify-center overflow-hidden rounded-xl ${field.indoor ? "bg-brand" : "bg-[#2f6b4a]"}`}
        >
          {photoId ? (
            <Image source={{ uri: fieldPhotoUrl(photoId) }} className="h-full w-full" />
          ) : (
            <View className="h-[88px]" style={{ transform: [{ scale: 0.24 }] }}>
              <Pitch />
            </View>
          )}
        </View>
        <View className="flex-1">
          <Text className="font-body-bold text-base text-ink">
            {field.complex.name} · {field.name}
          </Text>
          <Text className="font-body text-sm text-text-secondary">{details.join(" · ")}</Text>
        </View>
        <View className="items-end">
          <Text className="font-body-bold text-base text-ink">
            {formatPrice(field.priceFromMinor, field.priceToMinor)} AZN
          </Text>
          <Text className="font-body text-xs text-text-secondary">{t("fields.hour")}</Text>
        </View>
      </View>
      {field.hours && <NearestHours hours={field.hours} from={from} count={4} />}
    </Pressable>
  );
}
