import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useDispatch } from "react-redux";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Screen } from "@/shared/ui/Screen";
import { signedOut } from "./authSlice";

export function BlockedScreen() {
  const { t } = useTranslation();
  const dispatch = useDispatch();

  return (
    <Screen
      centered
      footer={<Button title={t("blocked.signIn")} onPress={() => dispatch(signedOut())} />}
    >
      <View className="items-center gap-4">
        <View className="h-24 w-24 items-center justify-center rounded-full bg-danger-soft">
          <Icon name="lock" size={44} color="#8e3329" />
        </View>
        <Text className="text-center font-heading text-[32px] leading-10 text-ink">
          {t("blocked.title")}
        </Text>
        <Text className="text-center font-body text-sm text-text-secondary">
          {t("blocked.text")}
        </Text>
      </View>
    </Screen>
  );
}
