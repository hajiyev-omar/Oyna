import "@/global.css";
import "@/shared/i18n";
import { Inter_400Regular, Inter_600SemiBold } from "@expo-google-fonts/inter";
import { Oswald_600SemiBold } from "@expo-google-fonts/oswald";
import { useFonts } from "expo-font";
import { Stack } from "expo-router";
import * as SplashScreen from "expo-splash-screen";
import { StatusBar } from "expo-status-bar";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { Provider } from "react-redux";
import { useRestoreSessionMutation } from "@/shared/api/authApi";
import { useGetProfileQuery } from "@/shared/api/profileApi";
import type { Ticket } from "@/shared/api/ticketsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { BlockedScreen } from "@/shared/auth/BlockedScreen";
import { LanguageScreen } from "@/shared/auth/LanguageScreen";
import { getSavedLanguage } from "@/shared/lib/language";
import { OfflineScannerButton } from "@/shared/scanner/OfflineScannerButton";
import { useOffline } from "@/shared/scanner/offlineSlice";
import { useOfflineWork } from "@/shared/scanner/useOfflineWork";
import { OfflineTickets } from "@/shared/tickets/OfflineTickets";
import { TicketView } from "@/shared/tickets/TicketView";
import { Button } from "@/shared/ui/Button";
import { LoadingScreen } from "@/shared/ui/LoadingScreen";
import { store } from "@/store/store";

SplashScreen.preventAutoHideAsync();

export default function RootLayout() {
  const [fontsLoaded, fontsError] = useFonts({
    Inter_400Regular,
    Inter_600SemiBold,
    Oswald_600SemiBold,
  });
  const isReady = fontsLoaded || !!fontsError;

  useEffect(() => {
    if (isReady) SplashScreen.hide();
  }, [isReady]);

  if (!isReady) return null;

  return (
    <Provider store={store}>
      <StatusBar style="dark" />
      <Navigation />
    </Provider>
  );
}

function Navigation() {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const [restoreSession] = useRestoreSessionMutation();
  const profile = useGetProfileQuery(user?.id ?? "", { skip: !user });

  // When the profile is already here, a failed refresh of it must not close the app.
  const profileError =
    !profile.currentData && profile.error && "status" in profile.error
      ? profile.error.status
      : null;
  const hasNoProfile = profileError === 404;

  const [hasLanguage, setHasLanguage] = useState(() => !!getSavedLanguage());

  // The scanner was opened without internet: nothing may close it while the session is coming back.
  const { isOpenedOffline } = useOffline();
  useOfflineWork();
  const [ticket, setTicket] = useState<Ticket>();

  if (!hasLanguage) return <LanguageScreen onDone={() => setHasLanguage(true)} />;
  if (!isOpenedOffline && (status === "loading" || (user && profile.isLoading))) {
    return <LoadingScreen />;
  }
  if (status === "blocked") return <BlockedScreen />;
  if (!isOpenedOffline && (status === "error" || (profileError && !hasNoProfile))) {
    if (ticket) return <TicketView ticket={ticket} onBack={() => setTicket(undefined)} />;
    return (
      <View className="flex-1 justify-center gap-4 bg-background px-5">
        <Text className="text-center font-body text-base text-ink">
          {t("errors.Client.Network")}
        </Text>
        <Button
          title={t("common.retry")}
          onPress={() => (user ? profile.refetch() : restoreSession())}
        />
        <OfflineTickets onOpen={setTicket} />
        <OfflineScannerButton />
      </View>
    );
  }

  // The one place that decides which screens are open right now.
  const isStaff = isOpenedOffline || !!user?.roles.includes("Staff");
  const isUnknown = isOpenedOffline && !profile.data && !hasNoProfile;
  // Staff of a field do not have to be players.
  const start = isUnknown
    ? "scanner/index"
    : !user
      ? "(auth)/login"
      : !hasNoProfile
        ? "(main)"
        : isStaff
          ? "scanner/index"
          : "(onboarding)/profile";

  return (
    <Stack screenOptions={{ headerShown: false }}>
      <Stack.Protected guard={start === "(auth)/login"} redirectTo={start}>
        <Stack.Screen name="(auth)/login" />
        <Stack.Screen name="(auth)/code" />
      </Stack.Protected>
      <Stack.Protected guard={isStaff} redirectTo={start}>
        <Stack.Screen name="scanner/index" />
        {/* A swipe must not close the scanner together with an open answer. */}
        <Stack.Screen name="scanner/[complexId]" options={{ gestureEnabled: false }} />
        <Stack.Screen name="scanner/[complexId]/matches" />
        <Stack.Screen name="scanner/[complexId]/manual" />
      </Stack.Protected>
      <Stack.Protected guard={!!user && hasNoProfile} redirectTo={start}>
        <Stack.Screen name="(onboarding)/profile" />
        <Stack.Screen name="(onboarding)/permissions" />
      </Stack.Protected>
      <Stack.Protected guard={start === "(main)"} redirectTo={start}>
        <Stack.Screen name="(main)" />
        <Stack.Screen name="fields/[id]" />
        <Stack.Screen name="new-match" />
        <Stack.Screen name="invite-code" />
        <Stack.Screen name="friends" />
        <Stack.Screen name="add-friend" />
        <Stack.Screen name="players/[id]" />
        <Stack.Screen name="ratings" />
        <Stack.Screen name="new-team" />
        <Stack.Screen name="teams/[id]" />
        <Stack.Screen name="teams/[id]/edit" />
        <Stack.Screen name="teams/[id]/roster" />
        <Stack.Screen name="teams/[id]/invite" />
        <Stack.Screen name="championships/index" />
        <Stack.Screen name="championships/[id]" />
        <Stack.Screen name="championships/[id]/apply" />
        <Stack.Screen name="championships/[id]/games" />
        <Stack.Screen name="forum/index" />
        <Stack.Screen name="forum/topics" />
        <Stack.Screen name="forum/[id]" />
        <Stack.Screen name="forum/new" />
        <Stack.Screen name="settings" />
        <Stack.Screen name="edit-profile" />
        <Stack.Screen name="matches/[id]" />
        <Stack.Screen name="matches/[id]/conditions" />
        <Stack.Screen name="matches/[id]/invite" />
        <Stack.Screen name="matches/[id]/requests" />
        <Stack.Screen name="matches/[id]/split" />
        <Stack.Screen name="matches/[id]/leave" />
        <Stack.Screen name="matches/[id]/ticket" />
        <Stack.Screen name="matches/[id]/result" />
        <Stack.Screen name="matches/[id]/score" />
        <Stack.Screen name="matches/[id]/dispute" />
        <Stack.Screen name="disputes/[id]" />
        <Stack.Screen name="disputes/[id]/statement" />
        <Stack.Screen name="matches/[id]/hand-over" />
        <Stack.Screen name="matches/[id]/cancel" />
        <Stack.Screen name="filters" options={{ presentation: "fullScreenModal" }} />
      </Stack.Protected>
    </Stack>
  );
}
