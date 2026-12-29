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
    <Pressable
      accessibilityRole="button"
      onPress={() => router.push({ pathname: "/fields/[id]", params: { id: field.id } })}
      className="overflow-hidden rounded-2xl border border-border bg-surface active:opacity-80"
    >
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
          <View className="mt-2.5">
            <NearestHours hours={field.hours} from={from} count={3} />
          </View>
        )}
      </View>
    </Pressable>
  );
}
