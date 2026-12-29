import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import type { Ticket } from "@/shared/api/ticketsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { InfoRow } from "@/shared/ui/InfoRow";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

export function RevokedTicket({ ticket, onBack }: { ticket: Ticket; onBack: () => void }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { user } = useAuth();
  const { revoked } = ticket;

  return (
    <Screen
      footer={
        <Button
          title={t(user ? "games.mine" : "common.back")}
          onPress={() =>
            user ? router.dismissTo({ pathname: "/games", params: { mode: "mine" } }) : onBack()
          }
        />
      }
    >
      <ScreenHeader
        title={t("ticket.title")}
        subtitle={`${dayLabel(ticket.startsAt)} · ${ticket.complexName} · ${ticket.fieldName}`}
        onBack={onBack}
      />
      <View className="gap-3">
        <View className="items-center gap-3.5 rounded-3xl border border-border bg-surface p-6">
          <View className="h-[220px] w-[220px] items-center justify-center rounded-2xl bg-surface-muted">
            <Icon name="qr" size={96} color="#9aa59f" />
          </View>
          <View className="h-[26px] justify-center rounded-lg bg-danger-soft px-2.5">
            <Text className="font-body-bold text-xs text-danger">{t("ticket.revoked")}</Text>
          </View>
          <Text className="text-center font-body-bold text-base text-ink">
            {t("ticket.revokedText")}
          </Text>
        </View>
        {revoked && (
          <View className="rounded-2xl border border-border bg-surface px-4 py-1">
            <InfoRow title={t("ticket.reason")} value={t(`ticket.reasons.${revoked.reason}`)} />
            <InfoRow title={t("ticket.when")} value={dayLabel(revoked.at)} isLast />
          </View>
        )}
      </View>
    </Screen>
  );
}
