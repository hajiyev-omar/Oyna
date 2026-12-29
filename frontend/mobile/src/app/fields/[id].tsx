import { router, useLocalSearchParams } from "expo-router";
import { StatusBar } from "expo-status-bar";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, Pressable, ScrollView, Share, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useHoldSlotMutation } from "@/shared/api/bookingsApi";
import {
  useGetFieldHoursQuery,
  useGetFieldQuery,
  type Field,
  type HourSlot,
} from "@/shared/api/fieldsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { DayStrip } from "@/shared/fields/DayStrip";
import { currentDate, useFilters } from "@/shared/fields/filtersSlice";
import { HoursGrid } from "@/shared/fields/HoursGrid";
import { PhotoGallery } from "@/shared/fields/PhotoGallery";
import { dayName, formatPrice } from "@/shared/lib/format";
import { useToday } from "@/shared/lib/useToday";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";

export default function FieldScreen() {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { data: field, error, refetch } = useGetFieldQuery(id, { refetchOnMountOrArgChange: 30 });

  return (
    <View className="flex-1 bg-background">
      {field ? (
        <FieldDetails field={field} />
      ) : (
        <View className="flex-1 justify-center gap-4 px-5">
          {error ? (
            <>
              <ErrorText error={error} />
              <Button title={t("common.retry")} onPress={refetch} />
            </>
          ) : (
            <ActivityIndicator color="#187a41" />
          )}
        </View>
      )}

      <View
        className="absolute left-5 right-5 flex-row justify-between"
        style={{ top: top + 10, pointerEvents: "box-none" }}
      >
        <RoundButton
          icon="back"
          label={t("common.back")}
          // A field opened by a link has no screen before it.
          onPress={() => (router.canGoBack() ? router.back() : router.replace("/"))}
        />
        {field && (
          <RoundButton icon="share" label={t("fields.share")} onPress={() => shareField(field)} />
        )}
      </View>
    </View>
  );
}

function shareField({ complex, name }: Field) {
  // A closed share window is not an error, and some browsers have none.
  Share.share({ message: `${complex.name} · ${name}\n${complex.address}` }).catch(() => {});
}

interface RoundButtonProps {
  icon: "back" | "share";
  label: string;
  onPress: () => void;
}

function RoundButton({ icon, label, onPress }: RoundButtonProps) {
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      onPress={onPress}
      className="h-11 w-11 items-center justify-center rounded-full bg-surface active:opacity-80"
    >
      <Icon name={icon} />
    </Pressable>
  );
}

function FieldInfo({ field }: { field: Field }) {
  const { t } = useTranslation();

  const details = [
    field.format.replace("x", "×"),
    t(field.indoor ? "fields.isIndoor" : "fields.isOutdoor"),
    t(`fields.surfaces.${field.surface}`),
    field.complex.address,
  ];

  return (
    <>
      <View className="gap-1">
        <Text accessibilityRole="header" className="font-heading text-2xl leading-8 text-ink">
          {field.complex.name} · {field.name}
        </Text>
        <Text className="font-body text-sm text-text-secondary">{details.join(" · ")}</Text>
      </View>
      {field.complex.amenities.length > 0 && (
        <View className="flex-row flex-wrap gap-2">
          {field.complex.amenities.map((amenity) => (
            <View
              key={amenity}
              className="h-8 justify-center rounded-full border border-border bg-surface px-3"
            >
              <Text className="font-body text-sm text-ink">{t(`amenities.${amenity}`)}</Text>
            </View>
          ))}
        </View>
      )}
    </>
  );
}

function FieldDetails({ field }: { field: Field }) {
  const { t } = useTranslation();
  const { top, bottom } = useSafeAreaInsets();
  const today = useToday();
  const filters = useFilters();
  // The day of the filter is only the first choice, the filter itself does not change here.
  const [chosenDay, setChosenDay] = useState(currentDate(filters, today) ?? today);
  const date = chosenDay < today ? today : chosenDay;

  const day = useGetFieldHoursQuery(
    { id: field.id, date },
    // Others book at the same time, so the hours are read again every minute.
    { refetchOnMountOrArgChange: true, pollingInterval: 60_000 },
  );
  const hours = day.currentData?.hours;

  const [holdSlot, { isLoading, error, reset }] = useHoldSlotMutation();
  const [startsAt, setStartsAt] = useState("");
  // Somebody can take the chosen hour while the player is looking at it.
  const chosen = hours?.find((hour) => hour.startsAt === startsAt && hour.status === "Free");

  function changeDay(value: string) {
    setChosenDay(value);
    setStartsAt("");
    reset();
  }

  function chooseHour(hour: HourSlot) {
    setStartsAt(hour.startsAt);
    reset();
  }

  async function hold() {
    const endsAt = new Date(Date.parse(startsAt) + 3_600_000).toISOString();
    const { data } = await holdSlot({ fieldId: field.id, startsAt, endsAt });
    if (data) router.push("/new-match");
  }

  return (
    <>
      <StatusBar style="light" />
      <ScrollView contentContainerStyle={{ paddingBottom: chosen ? 16 : bottom + 16 }}>
        <PhotoGallery photoIds={field.photoIds} indoor={field.indoor} height={top + 192} />
        <View className="-mt-5 gap-4 rounded-t-3xl bg-background px-5 pt-5">
          <FieldInfo field={field} />

          <View className="gap-2.5">
            <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
              {t("fields.freeTimes")}
            </Text>
            <DayStrip today={today} value={date} onChange={changeDay} />
            <ErrorText error={error} />
            {hours ? (
              hours.length > 0 ? (
                <HoursGrid hours={hours} chosen={chosen} onChoose={chooseHour} />
              ) : (
                <Text className="py-6 text-center font-body text-base text-text-secondary">
                  {t("fields.noFreeTimes")}
                </Text>
              )
            ) : day.isError ? (
              <View className="gap-3">
                <ErrorText error={day.error} />
                <Button title={t("common.retry")} onPress={day.refetch} />
              </View>
            ) : (
              <ActivityIndicator color="#187a41" className="py-6" />
            )}
          </View>

          <View className="rounded-2xl border border-border bg-surface px-4 py-1">
            {day.data && (
              <View className="flex-row items-center gap-3 border-b border-surface-muted py-3">
                <Icon name="clock" size={20} color="#187a41" />
                <Text className="flex-1 font-body text-sm text-ink">
                  {t("fields.freeCancellation", { value: day.data.freeCancellationHours })}
                </Text>
              </View>
            )}
            <View className="flex-row items-center gap-3 py-3">
              <Icon name="qr" size={20} color="#187a41" />
              <Text className="flex-1 font-body text-sm text-ink">{t("fields.qrAtEntrance")}</Text>
            </View>
          </View>
        </View>
      </ScrollView>

      {chosen && (
        <View
          className="flex-row items-center gap-4 border-t border-border bg-surface px-5 pt-3.5"
          style={{ paddingBottom: Math.max(bottom, 16) }}
        >
          <View>
            <Text className="font-body text-xs text-text-secondary">
              {t(`shortDays.${dayName(date)}`)}, {chosen.time} · {t("fields.oneHour")}
            </Text>
            <Text className="font-heading text-2xl leading-8 text-ink">
              {formatPrice(chosen.priceMinor, chosen.priceMinor)} AZN
            </Text>
          </View>
          <View className="flex-1">
            <Button title={t("fields.createMatch")} disabled={isLoading} onPress={hold} />
          </View>
        </View>
      )}
    </>
  );
}
