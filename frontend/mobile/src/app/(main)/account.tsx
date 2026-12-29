import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Text } from "react-native";
import { useSignOutMutation } from "@/shared/api/authApi";
import { useGetProfileQuery } from "@/shared/api/profileApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatPhone } from "@/shared/lib/phone";
import { Button } from "@/shared/ui/Button";
import { Logo } from "@/shared/ui/Logo";
import { Screen } from "@/shared/ui/Screen";

// Temporary profile tab until M-09 is built.
export default function AccountScreen() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const { data: profile } = useGetProfileQuery(user?.id ?? "", { skip: !user });
  const [signOut, { isLoading, error }] = useSignOutMutation();

  return (
    <Screen
      footer={
        <>
          {user?.roles.includes("Staff") && (
            <Button
              variant="outline"
              icon="scan"
              title={t("scanner.title")}
              onPress={() => router.push("/scanner")}
            />
          )}
          <Button title={t("common.signOut")} disabled={isLoading} onPress={() => signOut()} />
        </>
      }
    >
      <Logo />
      <Text className="mt-10 font-heading text-[32px] leading-10 text-ink">
        {profile?.name}
      </Text>
      {profile && (
        <Text className="font-body text-base text-ink">
          {t(`profile.positions.${profile.position}`)} · {profile.district} ·{" "}
          {t("home.rating")}: {profile.rating ?? t("home.newPlayer")}
        </Text>
      )}
      <Text className="font-body text-base text-text-secondary">
        {user && `${formatPhone(user.phone)} · ${user.roles.join(", ")}`}
      </Text>
      <ErrorText error={error} />
    </Screen>
  );
}
