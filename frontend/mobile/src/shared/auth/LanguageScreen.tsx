import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { languages, saveLanguage } from "@/shared/lib/language";
import { Button } from "@/shared/ui/Button";
import { Logo } from "@/shared/ui/Logo";
import { RadioCard } from "@/shared/ui/RadioCard";
import { Screen } from "@/shared/ui/Screen";

export function LanguageScreen({ onDone }: { onDone: () => void }) {
  const { t, i18n } = useTranslation();
  const [selected, setSelected] = useState(i18n.language);

  function select(code: string) {
    setSelected(code);
    i18n.changeLanguage(code);
  }

  function finish() {
    saveLanguage(selected);
    onDone();
  }

  return (
    <Screen footer={<Button title={t("common.continue")} onPress={finish} />}>
      <Logo />
      <View className="mb-6 mt-10 gap-1.5">
        <Text className="font-heading text-[32px] leading-10 text-ink">{t("language.title")}</Text>
        <Text className="font-body text-base text-text-secondary">
          Azərbaycan · Русский · English
        </Text>
      </View>
      <View className="gap-2">
        {languages.map(({ code, name }) => (
          <RadioCard
            key={code}
            title={name}
            text={code.toUpperCase()}
            selected={code === selected}
            onPress={() => select(code)}
          />
        ))}
      </View>
      <Text className="mt-6 font-body text-sm text-text-secondary">{t("language.hint")}</Text>
    </Screen>
  );
}
