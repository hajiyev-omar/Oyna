import { useTranslation } from "react-i18next";
import { ActivityIndicator, Text, View } from "react-native";

export function LoadingScreen() {
  const { t } = useTranslation();

  return (
    <View className="flex-1 bg-ink pb-12">
      <View className="flex-1 items-center justify-center gap-5">
        <View className="h-24 w-24 items-center justify-center rounded-[28px] bg-brand">
          <View className="h-11 w-11 rounded-full border-[8px] border-lime" />
        </View>
        <Text className="font-heading text-5xl leading-[56px] text-surface">Oyna</Text>
        <Text className="font-body text-base text-[#c9d6cf]">{t("common.slogan")}</Text>
      </View>
      <ActivityIndicator color="#b8e94a" />
    </View>
  );
}
