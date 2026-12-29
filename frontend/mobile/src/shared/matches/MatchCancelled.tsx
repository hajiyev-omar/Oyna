import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { Match } from "@/shared/api/matchesApi";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Screen } from "@/shared/ui/Screen";

interface Props {
  match: Match;
  // The day, the hour and the field.
  place: string;
}

export function MatchCancelled({ match, place }: Props) {
  const { t } = useTranslation();
  const isNotGathered = match.cancelReason === "NotGathered";

  return (
    <Screen
      centered
      footer={
        <>
          {match.me.isCaptain && (
            <Button
              title={t("matchCancelled.createAgain")}
              onPress={() =>
                router.dismissTo({ pathname: "/fields/[id]", params: { id: match.field.id } })
              }
            />
          )}
          <Button
            variant={match.me.isCaptain ? "text" : "primary"}
            title={t("holdExpired.toFields")}
            onPress={() => router.dismissTo("/")}
          />
        </>
      }
    >
      <View className="gap-4">
        <View className="h-24 w-24 items-center justify-center self-center rounded-full bg-danger-soft">
          <Icon name="cancel" size={48} color="#8e3329" />
        </View>
        <Text
          accessibilityRole="header"
          className="text-center font-heading text-[32px] leading-10 text-ink"
        >
          {t(isNotGathered ? "matchCancelled.notGathered" : "matchCancelled.title")}
        </Text>
        <Text className="text-center font-body text-base text-text-secondary">{place}</Text>
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <View className="flex-row items-center justify-between gap-3 border-b border-surface-muted py-3">
            <Text className="flex-1 font-body text-sm text-text-secondary">
              {t("matchCancelled.joined")}
            </Text>
            <Text className="font-body-bold text-sm text-ink">
              {match.takenSeats} / {match.capacity}
            </Text>
          </View>
          <View className="flex-row items-center justify-between gap-3 py-3">
            <Text className="flex-1 font-body text-sm text-text-secondary">
              {t("matchCancelled.status")}
            </Text>
            <View className="h-[26px] justify-center rounded-lg bg-warning-soft px-2.5">
              <Text className="font-body-bold text-xs text-warning-text">
                {t("matchCancelled.cancelled")}
              </Text>
            </View>
          </View>
        </View>
        {match.cancelReason && (
          <Text className="text-center font-body text-sm text-text-secondary">
            {t(`matchCancelled.reasons.${match.cancelReason}`)}
          </Text>
        )}
      </View>
    </Screen>
  );
}
