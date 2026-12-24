import { useTranslation } from "react-i18next";
import { Text, TextInput, View } from "react-native";

interface Props {
  code: string;
  onChange: (code: string) => void;
}

// Six boxes only show the digits. The real input is one field with transparent text on top
// of them, so pasting and SMS autofill work. Do not hide it with opacity: iOS ignores taps
// on fully transparent views, and the keyboard would not open again.
export function CodeInput({ code, onChange }: Props) {
  const { t } = useTranslation();

  return (
    <View>
      <View className="flex-row gap-2">
        {[0, 1, 2, 3, 4, 5].map((index) => (
          <View
            key={index}
            className={`h-[60px] flex-1 items-center justify-center rounded-xl bg-surface ${index === code.length ? "border-2 border-brand" : "border border-border"}`}
          >
            <Text className="font-heading text-[28px] text-ink">{code[index]}</Text>
          </View>
        ))}
      </View>
      <TextInput
        accessibilityLabel={t("auth.code")}
        autoFocus
        keyboardType="number-pad"
        autoComplete="one-time-code"
        maxLength={6}
        caretHidden
        value={code}
        onChangeText={(text) => onChange(text.replace(/\D/g, ""))}
        className="absolute inset-0 text-transparent"
      />
    </View>
  );
}
