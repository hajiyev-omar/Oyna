import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { TeamRole } from "@/shared/api/teamsApi";

// Ordinary players have no badge.
export function RoleBadge({ role, isOnDark }: { role: TeamRole; isOnDark?: boolean }) {
  const { t } = useTranslation();
  if (role === "Player") return null;

  const isCaptain = role === "Captain";
  const box = isOnDark ? "bg-lime" : isCaptain ? "bg-ink" : "bg-surface-muted";
  const text = isOnDark ? "text-ink" : isCaptain ? "text-lime" : "text-text-secondary";

  return (
    <View className={`h-[26px] justify-center rounded-lg px-2.5 ${box}`}>
      <Text className={`font-body-bold text-xs ${text}`}>{t(`teams.roles.${role}`)}</Text>
    </View>
  );
}
