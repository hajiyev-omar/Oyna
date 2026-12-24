import { router } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useRequestCodeMutation } from "@/shared/api/authApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PhoneInput } from "@/shared/auth/PhoneInput";
import { Button } from "@/shared/ui/Button";
import { Logo } from "@/shared/ui/Logo";
import { Screen } from "@/shared/ui/Screen";

export default function LoginScreen() {
  const { t } = useTranslation();
  const [digits, setDigits] = useState("");
  const [requestCode, { isLoading, error, reset }] = useRequestCodeMutation();

  const phone = "+994" + digits;
  const tooManyRequests = error && "status" in error && error.status === 429;

  function openCodeScreen(resendIn: number) {
    router.push({ pathname: "/code", params: { phone, resendIn } });
  }

  function changePhone(value: string) {
    setDigits(value);
    reset();
  }

  async function sendCode() {
    const { data } = await requestCode(phone);
    if (data) openCodeScreen(data.resendInSeconds);
  }

  return (
    <Screen
      footer={
        <>
          <Button
            title={t("auth.getCode")}
            disabled={digits.length < 9 || isLoading}
            onPress={sendCode}
          />
          {tooManyRequests && (
            <Button variant="text" title={t("auth.haveCode")} onPress={() => openCodeScreen(0)} />
          )}
          <Text className="text-center font-body text-xs text-text-secondary">
            {t("auth.terms")}
          </Text>
        </>
      }
    >
      <Logo />
      <View className="mb-7 mt-10 gap-2">
        <Text className="font-heading text-[32px] leading-10 text-ink">{t("auth.title")}</Text>
        <Text className="font-body text-base text-text-secondary">{t("auth.subtitle")}</Text>
      </View>
      <View className="gap-2.5">
        <PhoneInput digits={digits} onChange={changePhone} />
        <ErrorText error={error} />
      </View>
    </Screen>
  );
}
