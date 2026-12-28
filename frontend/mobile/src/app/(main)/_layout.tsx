import { Tabs } from "expo-router";
import { useTranslation } from "react-i18next";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { Icon } from "@/shared/ui/Icon";

export default function MainLayout() {
  const { t } = useTranslation();
  const { bottom } = useSafeAreaInsets();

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
        name="account"
        options={{
          title: t("tabs.profile"),
          tabBarIcon: ({ color }) => <Icon name="person" size={24} color={String(color)} />,
        }}
      />
    </Tabs>
  );
}
