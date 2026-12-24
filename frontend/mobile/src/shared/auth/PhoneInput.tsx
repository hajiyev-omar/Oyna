import { useTranslation } from "react-i18next";
import { Text, TextInput, View } from "react-native";
import { formatLocal, toLocalDigits } from "@/shared/lib/phone";

interface Props {
  digits: string;
  onChange: (digits: string) => void;
}

export function PhoneInput({ digits, onChange }: Props) {
  const { t } = useTranslation();

  return (
    <View className="gap-1.5">
      <Text className="font-body-bold text-sm text-ink">{t("auth.phone")}</Text>
      <View className="h-[52px] flex-row items-center gap-2.5 rounded-xl border-2 border-brand bg-surface px-3.5">
        <Text className="font-body-bold text-base text-ink">+994</Text>
        <View className="h-6 w-px bg-border" />
        <TextInput
          accessibilityLabel={t("auth.phone")}
          autoFocus
          keyboardType="phone-pad"
          autoComplete="tel"
          placeholder="00 000 00 00"
          placeholderTextColor="#4d5b54"
          value={formatLocal(digits)}
          onChangeText={(text) => onChange(toLocalDigits(text))}
          className="h-full flex-1 font-body text-[16px] text-ink"
        />
      </View>
      <Text className="font-body text-xs text-text-secondary">{t("auth.phoneHint")}</Text>
    </View>
  );
}
