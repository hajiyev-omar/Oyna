import { activateKeepAwakeAsync, deactivateKeepAwake } from "expo-keep-awake";
import { TOTP } from "otpauth";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import QRCode from "react-native-qrcode-svg";
import type { Ticket } from "@/shared/api/ticketsApi";

interface Props {
  ticket: Ticket;
  code: NonNullable<Ticket["code"]>;
}

// The QR changes every 15 seconds. It is counted on the phone, without internet.
export function TicketCode({ ticket, code }: Props) {
  const { t } = useTranslation();
  const [now, setNow] = useState(() => Date.now());

  // The screen must not go dark in the queue. When the phone refuses it, the ticket still works.
  useEffect(() => {
    activateKeepAwakeAsync("ticket").catch(() => {});
    return () => {
      deactivateKeepAwake("ticket").catch(() => {});
    };
  }, []);

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 500);
    return () => clearInterval(timer);
  }, []);

  const serverNow = now - ticket.clockShift;
  const digits = new TOTP(code).generate({ timestamp: serverNow });
  const secondsLeft = code.period - (Math.floor(serverNow / 1000) % code.period);

  return (
    <View className="gap-4">
      <View
        accessible
        accessibilityRole="image"
        accessibilityLabel={t("ticket.qr")}
        className="self-center rounded-2xl border border-border bg-white p-3"
      >
        <QRCode value={`OYNA1.${ticket.id}.${digits}`} size={210} color="#0f2a1f" ecl="M" />
      </View>
      {/* Staff type these digits when the camera does not work. */}
      <Text selectable className="text-center font-heading text-2xl leading-8 text-ink">
        {digits.slice(0, 4)} {digits.slice(4)}
      </Text>
      <View className="gap-2">
        <View className="h-1.5 overflow-hidden rounded-full bg-surface-muted">
          <View
            className="h-1.5 rounded-full bg-brand"
            style={{ width: `${(secondsLeft / code.period) * 100}%` }}
          />
        </View>
        <View className="flex-row flex-wrap justify-between gap-x-2">
          <Text className="font-body text-sm text-text-secondary">
            {t("ticket.newCode", { value: secondsLeft })}
          </Text>
          <Text className="font-body text-sm text-text-secondary">{t("ticket.noScreenshot")}</Text>
        </View>
      </View>
    </View>
  );
}
