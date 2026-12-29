import { router, useFocusEffect } from "expo-router";
import { useCallback } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, Pressable, Text, View } from "react-native";
import { useSignOutMutation } from "@/shared/api/authApi";
import { profileApi } from "@/shared/api/profileApi";
import { isConnectionError, useGetWorkComplexesQuery } from "@/shared/api/scannerApi";
import { useAuth } from "@/shared/auth/authSlice";
import { OfflineNotes } from "@/shared/scanner/OfflineNotes";
import { useOffline } from "@/shared/scanner/offlineSlice";
import {
  ErrorBox,
  RoundButton,
  ScannerHeader,
  ScannerScreen,
} from "@/shared/scanner/ScannerScreen";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { goBack } from "@/shared/ui/ScreenHeader";

// S-00: where the staff member works today.
export default function ScannerComplexesScreen() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const userId = user?.id ?? "";
  // Staff can also play: then they come here from the profile tab and can go back.
  // Only the answer that is already here: asking again after a 404 would show the loading screen of the app.
  const { currentData: profile } = profileApi.endpoints.getProfile.useQueryState(userId);
  const { data, error, isFetching, refetch } = useGetWorkComplexesQuery(userId, { skip: !user });

  // Again after every return from the scanner: the owner can remove the person at any moment.
  useFocusEffect(
    useCallback(() => {
      if (userId) refetch();
    }, [refetch, userId]),
  );
  // Without internet only the complex of the saved list can be opened.
  const { day: saved, entries } = useOffline();
  const isOffline = !user || isConnectionError(error);
  const items =
    data?.items ??
    (isOffline && saved
      ? [
          {
            id: saved.day.complexId,
            name: saved.day.complexName,
            fieldCount: saved.day.fields.length,
            matchesToday: saved.day.matches.length,
          },
        ]
      : undefined);
  const [signOut, exit] = useSignOutMutation();

  return (
    <ScannerScreen
      header={
        <ScannerHeader
          title={t("scanner.appTitle")}
          subtitle={[profile?.name, t("scanner.staff")].filter(Boolean).join(" · ")}
          onBack={profile && goBack}
        >
          {user && !profile && (
            <RoundButton
              icon="exit"
              label={t("common.signOut")}
              disabled={exit.isLoading}
              onPress={() => signOut()}
            />
          )}
        </ScannerHeader>
      }
      footer={
        user &&
        !profile && (
          <Button
            variant="dark"
            title={t("scanner.play")}
            onPress={() => router.push("/profile")}
          />
        )
      }
    >
      <OfflineNotes isOffline={isOffline} saved={saved} unsentCount={entries.length} />
      <ErrorBox error={exit.error ?? (isOffline ? undefined : error)} />
      {error && (
        <Button variant="lime" title={t("common.retry")} disabled={isFetching} onPress={refetch} />
      )}
      {!items && !error && <ActivityIndicator color="#b8e94a" />}
      {data?.items.length === 0 && (
        <>
          <Text className="font-body text-base text-on-night">{t("scanner.noComplexes")}</Text>
          <Button
            variant="dark"
            icon="refresh"
            title={t("scanner.refresh")}
            disabled={isFetching}
            onPress={refetch}
          />
        </>
      )}
      {items && items.length > 0 && (
        <>
          <Text className="font-body text-base text-on-night">{t("scanner.whereToday")}</Text>
          <View className="rounded-2xl bg-night-surface px-4 py-1">
            {items.map((complex, index) => (
              <Pressable
                key={complex.id}
                accessibilityRole="button"
                onPress={() =>
                  router.push({
                    pathname: "/scanner/[complexId]",
                    params: { complexId: complex.id },
                  })
                }
                className={`flex-row items-center gap-3 py-2.5 active:opacity-80 ${index > 0 ? "border-t border-night-border" : ""}`}
              >
                <View className="h-10 w-10 items-center justify-center rounded-xl bg-night-border">
                  <Icon name="building" color={complex.matchesToday > 0 ? "#b8e94a" : "#fcfdfb"} />
                </View>
                <View className="flex-1">
                  <Text className="font-body-bold text-base text-surface">{complex.name}</Text>
                  <Text className="font-body text-sm text-on-night">
                    {t("scanner.complexInfo", {
                      fields: complex.fieldCount,
                      matches: complex.matchesToday,
                    })}
                  </Text>
                </View>
                <Icon name="forward" color="#c9d6cf" />
              </Pressable>
            ))}
          </View>
          <Text className="font-body text-sm text-on-night">{t("scanner.allFieldsHint")}</Text>
        </>
      )}
    </ScannerScreen>
  );
}
