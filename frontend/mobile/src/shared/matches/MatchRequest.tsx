import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useWithdrawRequestMutation, type Match } from "@/shared/api/matchesApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import type { GamesMode } from "./GamesHeader";

const toGames = (mode: GamesMode) => router.dismissTo({ pathname: "/games", params: { mode } });

// The player has asked for a place and waits for the captain.
export function RequestSent({ match }: { match: Match }) {
  const { t } = useTranslation();
  const [withdraw, { isLoading, isSuccess, error }] = useWithdrawRequestMutation();

  return (
    <Screen
      footer={
        <>
          <ErrorText error={error} />
          <Button title={t("request.toMyGames")} onPress={() => toGames("mine")} />
          <Button
            variant="text"
            title={t("request.withdraw")}
            disabled={isLoading || isSuccess}
            onPress={() => withdraw(match.id)}
          />
        </>
      }
    >
      <Header match={match} />
      <View className="flex-1 justify-center gap-4 py-6">
        <View className="h-24 w-24 items-center justify-center self-center rounded-full bg-warning-soft">
          <Icon name="clock" size={48} color="#3a2a05" />
        </View>
        <Text
          accessibilityRole="header"
          className="text-center font-heading text-[32px] leading-10 text-ink"
        >
          {t("request.waiting")}
        </Text>
        <Text className="text-center font-body text-base text-text-secondary">
          {t("request.sent")}
        </Text>
        <View className="rounded-2xl border border-border bg-surface px-4 py-3.5">
          <Text className="font-body text-sm text-text-secondary">{t("request.hint")}</Text>
        </View>
      </View>
    </Screen>
  );
}

// The match became full before the captain answered.
export function RequestClosed({ match }: { match: Match }) {
  const { t } = useTranslation();

  return (
    <Screen>
      <Header match={match} />
      <View className="flex-1 items-center justify-center gap-3 py-6">
        <View className="h-[72px] w-[72px] items-center justify-center rounded-full bg-brand-soft">
          <Icon name="cancel" size={32} color="#187a41" />
        </View>
        <Text accessibilityRole="header" className="text-center font-body-bold text-lg text-ink">
          {t("request.closed")}
        </Text>
        <Text className="text-center font-body text-sm text-text-secondary">
          {t("request.closedHint")}
        </Text>
        <Button title={t("request.toGames")} onPress={() => toGames("open")} />
      </View>
    </Screen>
  );
}

function Header({ match }: { match: Match }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();

  return (
    <ScreenHeader
      title={t("openMatch.title")}
      subtitle={`${dayLabel(match.startsAt)} · ${match.field.complexName}`}
    />
  );
}
