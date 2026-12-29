import { router, Tabs } from "expo-router";
import { useEffect } from "react";
import { useTranslation } from "react-i18next";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useDispatch } from "react-redux";
import { bookingsApi } from "@/shared/api/bookingsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { useKeepTickets } from "@/shared/tickets/useKeepTickets";
import { Icon } from "@/shared/ui/Icon";
import type { AppDispatch } from "@/store/store";

export default function MainLayout() {
  const { t } = useTranslation();
  const { bottom } = useSafeAreaInsets();
  const { user } = useAuth();
  const dispatch = useDispatch<AppDispatch>();
  const userId = user?.id;
  useKeepTickets(userId);

  // The app was closed while a match was being created: go on with the form.
  useEffect(() => {
    if (!userId) return;
    dispatch(bookingsApi.endpoints.getCurrentHold.initiate(userId, { subscribe: false }))
      .unwrap()
      .then(
        () => router.navigate("/new-match"),
        () => {},
      );
  }, [dispatch, userId]);

  return (
    <Tabs
      screenOptions={{
        headerShown: false,
        tabBarActiveTintColor: "#187a41",
        tabBarInactiveTintColor: "#4d5b54",
        tabBarLabelStyle: { fontFamily: "Inter_600SemiBold", fontSize: 12 },
        tabBarStyle: {
          height: 60 + bottom,
          paddingTop: 6,
          backgroundColor: "#fcfdfb",
          borderTopColor: "#d9ded6",
        },
      }}
    >
      <Tabs.Screen
        name="index"
        options={{
          title: t("tabs.fields"),
          tabBarIcon: ({ color }) => <Icon name="field" size={24} color={String(color)} />,
        }}
      />
      <Tabs.Screen
        name="games"
        options={{
          title: t("tabs.games"),
          tabBarIcon: ({ color }) => <Icon name="ball" size={24} color={String(color)} />,
        }}
      />
      <Tabs.Screen
        name="teams"
        options={{
          title: t("tabs.teams"),
          tabBarIcon: ({ color }) => <Icon name="team" size={24} color={String(color)} />,
        }}
      />
      <Tabs.Screen
        name="account"
        options={{
          title: t("tabs.profile"),
          tabBarIcon: ({ color }) => <Icon name="person" size={24} color={String(color)} />,
        }}
      />
    </Tabs>
  );
}
