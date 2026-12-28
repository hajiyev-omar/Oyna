import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useDispatch } from "react-redux";
import { baseApi } from "@/shared/api/baseApi";
import { askLocation, askNotifications } from "@/shared/lib/permissions";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";

export default function PermissionsScreen() {
  const { t } = useTranslation();
  const dispatch = useDispatch();

  // The profile is loaded again, and the app opens the main screen.
  function finish() {
    dispatch(baseApi.util.invalidateTags(["Profile"]));
  }

  async function allow() {
    try {
      await askLocation();
      await askNotifications();
    } finally {
      // The app works without the permissions, so the answer does not matter here.
      finish();
    }
  }

  return (
    <Screen
      footer={
        <>
          <Button title={t("permissions.allow")} onPress={allow} />
          <Button variant="text" title={t("permissions.skip")} onPress={finish} />
        </>
      }
    >
      <Text className="font-body text-xs text-text-secondary">{t("common.step", { step: 2 })}</Text>
      <View className="mb-4 mt-5 gap-2">
        <Text className="font-heading text-[32px] leading-10 text-ink">
          {t("permissions.title")}
        </Text>
        <Text className="font-body text-base text-text-secondary">
          {t("permissions.subtitle")}
        </Text>
      </View>
      <View className="gap-4">
        <PermissionCard
          icon="location"
          title={t("permissions.location")}
          text={t("permissions.locationText")}
        />
        <PermissionCard
          icon="bell"
          title={t("permissions.notifications")}
          text={t("permissions.notificationsText")}
        />
        <Note tone="neutral">{t("permissions.hint")}</Note>
      </View>
    </Screen>
  );
}

interface CardProps {
  icon: "location" | "bell";
  title: string;
  text: string;
}

function PermissionCard({ icon, title, text }: CardProps) {
  return (
    <View className="flex-row gap-3.5 rounded-2xl border border-border bg-surface p-4">
      <View className="h-12 w-12 items-center justify-center rounded-[14px] bg-brand-soft">
        <Icon name={icon} size={24} color="#187a41" />
      </View>
      <View className="flex-1 gap-0.5">
        <Text className="font-body-bold text-base text-ink">{title}</Text>
        <Text className="font-body text-sm text-text-secondary">{text}</Text>
      </View>
    </View>
  );
}
