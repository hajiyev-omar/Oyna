import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { Hold } from "@/shared/api/bookingsApi";
import type { Field } from "@/shared/api/fieldsApi";
import { bakuDay, bakuTime, dayName } from "@/shared/lib/format";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";

export function HoldExpired({ hold, field }: { hold: Hold; field: Field }) {
  const { t } = useTranslation();
  const day = t(`days.${dayName(bakuDay(hold.startsAt))}`);

  return (
    <Screen
      centered
      footer={
        <>
          <Button
            title={t("holdExpired.chooseAgain")}
            onPress={() =>
              router.dismissTo({ pathname: "/fields/[id]", params: { id: hold.fieldId } })
            }
          />
          <Button
            variant="text"
            title={t("holdExpired.toFields")}
            onPress={() => router.dismissTo("/")}
          />
        </>
      }
    >
      <View className="gap-4">
        <View className="h-24 w-24 items-center justify-center self-center rounded-full bg-warning-soft">
          <Icon name="clock" size={48} color="#3a2a05" />
        </View>
        <Text
          accessibilityRole="header"
          className="text-center font-heading text-[32px] leading-10 text-ink"
        >
          {t("holdExpired.title")}
        </Text>
        <Text className="text-center font-body text-base text-text-secondary">
          {day}, {bakuTime(hold.startsAt)} · {field.complex.name} · {field.name}
        </Text>
        <View className="rounded-2xl border border-border bg-surface px-4 py-3.5">
          <Text className="font-body text-sm text-text-secondary">{t("holdExpired.text")}</Text>
        </View>
        <Note tone="info">{t("holdExpired.note")}</Note>
      </View>
    </Screen>
  );
}
