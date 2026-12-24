import { useTranslation } from "react-i18next";
import { Text } from "react-native";
import { useSignOutMutation } from "@/shared/api/authApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatPhone } from "@/shared/lib/phone";
import { Button } from "@/shared/ui/Button";
import { Logo } from "@/shared/ui/Logo";
import { Screen } from "@/shared/ui/Screen";

// Temporary home screen: shows who is signed in.
export default function HomeScreen() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [signOut, { isLoading, error }] = useSignOutMutation();

  return (
    <Screen
      footer={
        <Button title={t("common.signOut")} disabled={isLoading} onPress={() => signOut()} />
      }
    >
      <Logo />
      <Text className="mt-10 font-heading text-[32px] leading-10 text-ink">
        {t("home.signedInAs")}
      </Text>
      <Text className="font-body text-base text-text-secondary">
        {user && `${formatPhone(user.phone)} · ${user.roles.join(", ")}`}
      </Text>
      <ErrorText error={error} />
    </Screen>
  );
}
