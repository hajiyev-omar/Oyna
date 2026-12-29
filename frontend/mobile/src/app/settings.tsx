import Constants from "expo-constants";
import { router } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useSignOutMutation } from "@/shared/api/authApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { languages, saveLanguage } from "@/shared/lib/language";
import { maskPhone } from "@/shared/lib/phone";
import { Menu, MenuRow } from "@/shared/profile/MenuRow";
import { OptionList } from "@/shared/ui/OptionList";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

const codes = languages.map(({ code }) => code);
const languageName = (code: string) => languages.find((item) => item.code === code)?.name ?? code;

// M-08
export default function SettingsScreen() {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const [isLanguageOpen, setIsLanguageOpen] = useState(false);
  const [signOut, { isLoading, error }] = useSignOutMutation();

  function changeLanguage(code: string) {
    i18n.changeLanguage(code);
    saveLanguage(code);
  }

  return (
    <Screen>
      <ScreenHeader title={t("account.settings")} />
      <View className="gap-3">
        <Menu>
          <MenuRow
            icon="edit"
            title={t("account.edit")}
            onPress={() => router.push("/edit-profile")}
          />
          <MenuRow
            icon="language"
            title={t("account.language")}
            value={languageName(i18n.language)}
            onPress={() => setIsLanguageOpen(true)}
          />
          <MenuRow
            isLast
            icon="phone"
            title={t("account.phone")}
            value={user ? maskPhone(user.phone) : ""}
          />
        </Menu>
        <Text className="font-body text-xs text-text-secondary">{t("account.phoneHint")}</Text>
        <ErrorText error={error} />
        <Menu>
          <MenuRow
            isDanger
            isLast
            icon="exit"
            title={t("common.signOut")}
            disabled={isLoading}
            onPress={() => signOut()}
          />
        </Menu>
        <Text className="text-center font-body text-xs text-text-secondary">
          Oyna {Constants.expoConfig?.version}
        </Text>
      </View>
      <OptionList
        isOpen={isLanguageOpen}
        options={codes}
        value={i18n.language}
        getLabel={languageName}
        onChange={changeLanguage}
        onClose={() => setIsLanguageOpen(false)}
      />
    </Screen>
  );
}
