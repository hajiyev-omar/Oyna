import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useGetMyMatchesQuery } from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { bakuDay, bakuTime, formatDay } from "@/shared/lib/format";
import { useToday } from "@/shared/lib/useToday";
import { Icon } from "@/shared/ui/Icon";

export function NextMatchCard() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const today = useToday();
  const { data } = useGetMyMatchesQuery(user?.id ?? "", {
    skip: !user,
    refetchOnMountOrArgChange: true,
  });

  const match = data?.upcoming[0];
  if (!match) return null;

  const day = bakuDay(match.startsAt);
  const daysLeft = (Date.parse(day) - Date.parse(today)) / 86_400_000;
  const dayName =
    daysLeft === 0 ? t("fields.today") : daysLeft === 1 ? t("fields.tomorrow") : formatDay(day);

  return (
    <Pressable
      accessibilityRole="button"
      onPress={() => router.push({ pathname: "/matches/[id]", params: { id: match.id } })}
      className="flex-row items-center gap-3.5 rounded-2xl bg-ink p-4 active:opacity-80"
    >
      <View className="h-11 w-11 items-center justify-center rounded-xl bg-lime">
        <Icon name="calendar" size={24} />
      </View>
      <View className="flex-1 gap-0.5">
        <Text className="font-body-bold text-xs uppercase text-lime">{t("fields.nextMatch")}</Text>
        <Text className="font-body-bold text-base text-surface">
          {dayName} · {bakuTime(match.startsAt)}
        </Text>
        <Text className="font-body text-[13px] text-[#c9d3cc]">
          {match.field.complexName} · {match.field.name}
        </Text>
      </View>
    </Pressable>
  );
}
