import { router, useLocalSearchParams } from "expo-router";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useRequestCodeMutation, useSignInMutation } from "@/shared/api/authApi";
import { CodeInput } from "@/shared/auth/CodeInput";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatPhone, maskPhone } from "@/shared/lib/phone";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";

export default function CodeScreen() {
  const { t } = useTranslation();
  const { phone, resendIn } = useLocalSearchParams<{ phone: string; resendIn: string }>();
  const [code, setCode] = useState("");
  const [secondsLeft, setSecondsLeft] = useState(Number(resendIn));
  const [requestCode, codeRequest] = useRequestCodeMutation();
  const [signIn, signInRequest] = useSignInMutation();

  const isLoading = codeRequest.isLoading || signInRequest.isLoading;

  useEffect(() => {
    if (secondsLeft <= 0) return;
    const timer = setTimeout(() => setSecondsLeft(secondsLeft - 1), 1000);
    return () => clearTimeout(timer);
  }, [secondsLeft]);

  async function resend() {
    signInRequest.reset();
    const { data } = await requestCode(phone);
    if (data) {
      setCode("");
      setSecondsLeft(data.resendInSeconds);
    }
  }

  function submit() {
    codeRequest.reset();
    signIn({ phone, code });
  }

  return (
    <Screen
      footer={
        <>
          <Button
            title={t("auth.submit")}
            disabled={code.length < 6 || isLoading}
            onPress={submit}
          />
          <Button variant="text" title={t("auth.changePhone")} onPress={() => router.back()} />
        </>
      }
    >
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={t("common.back")}
        onPress={() => router.back()}
        className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface"
      >
        <Icon name="back" />
      </Pressable>

      <View className="mb-7 mt-5 gap-2">
        <Text className="font-heading text-[32px] leading-10 text-ink">{t("auth.codeTitle")}</Text>
        <Text className="font-body text-base text-text-secondary">
          {t("auth.codeSent", { phone: formatPhone(phone) })}
        </Text>
      </View>

      <View className="gap-2">
        <CodeInput code={code} onChange={setCode} />
        <ErrorText error={codeRequest.error ?? signInRequest.error} />
      </View>

      <View className="mt-5 h-11 flex-row items-center justify-between">
        {secondsLeft > 0 ? (
          <>
            <Text className="font-body text-sm text-text-secondary">{t("auth.resend")}</Text>
            <Text className="font-body-bold text-sm text-ink">{formatTime(secondsLeft)}</Text>
          </>
        ) : (
          <Pressable
            accessibilityRole="button"
            disabled={isLoading}
            onPress={resend}
            className="h-11 justify-center"
          >
            <Text className="font-body-bold text-sm text-brand">{t("auth.resend")}</Text>
          </Pressable>
        )}
      </View>
      {secondsLeft <= 0 && (
        <Note tone="info">{t("auth.smsHelp", { phone: maskPhone(phone) })}</Note>
      )}
    </Screen>
  );
}

function formatTime(seconds: number) {
  const minutes = Math.floor(seconds / 60);
  const rest = String(seconds % 60).padStart(2, "0");
  return `${minutes}:${rest}`;
}
