import { StatusBar } from "expo-status-bar";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Linking, Platform, Pressable, ScrollView, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import type { Match } from "@/shared/api/matchesApi";
import type { Profile } from "@/shared/api/profileApi";
import type { Ticket } from "@/shared/api/ticketsApi";
import { bakuTime } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { useDuration } from "@/shared/lib/useDuration";
import { useSecondsLeft } from "@/shared/lib/useSecondsLeft";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { BrightnessButton } from "./BrightnessButton";
import { PhotoNeeded } from "./PhotoNeeded";
import { RevokedTicket } from "./RevokedTicket";
import { TicketCode } from "./TicketCode";

interface Props {
  ticket: Ticket;
  onBack: () => void;
  // These two are not known when the app was started without internet.
  profile?: Profile;
  field?: Match["field"];
}

export function TicketView({ ticket, onBack, profile, field }: Props) {
  const { t } = useTranslation();
  const { top, bottom } = useSafeAreaInsets();
  const dayLabel = useDayLabel();
  const duration = useDuration();
  const secondsToOpen = useSecondsLeft(Date.parse(ticket.opensAt) + ticket.clockShift);
  const secondsToEnd = useSecondsLeft(Date.parse(ticket.validUntil) + ticket.clockShift);

  if (ticket.status === "Revoked") return <RevokedTicket ticket={ticket} onBack={onBack} />;

  const isOver = secondsToEnd === 0;
  const isOpen = secondsToOpen === 0 && !isOver;
  const status = isOver
    ? "ticket.over"
    : ticket.status === "NoPhoto"
      ? "ticket.noPhoto"
      : ticket.enteredAt
        ? "ticket.entered"
        : isOpen
          ? "ticket.active"
          : "ticket.soon";

  function content(): ReactNode {
    if (isOver) return <Message icon="clock" text={t("ticket.overHint")} />;
    if (ticket.status === "NoPhoto") return <PhotoNeeded />;
    if (!isOpen) {
      return (
        <Message
          icon="lock"
          title={t("ticket.opensAt", { time: bakuTime(ticket.opensAt) })}
          text={t("ticket.opensIn", { time: duration(secondsToOpen) })}
        />
      );
    }
    return ticket.code && <TicketCode ticket={ticket} code={ticket.code} />;
  }

  return (
    <View className="flex-1 bg-ink">
      <StatusBar style="light" />
      <ScrollView contentContainerStyle={{ padding: 20, paddingTop: top + 10, gap: 16 }}>
        <View className="flex-row items-center gap-3">
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={t("common.back")}
            onPress={onBack}
            className="h-11 w-11 items-center justify-center rounded-full bg-[#1f3a2e] active:opacity-80"
          >
            <Icon name="back" color="#fcfdfb" />
          </Pressable>
          <Text
            accessibilityRole="header"
            className="flex-1 font-heading text-2xl leading-8 text-surface"
          >
            {t("ticket.title")}
          </Text>
          <View className="h-7 justify-center rounded-lg bg-[#1f3a2e] px-2.5">
            <Text
              className={`font-body-bold text-xs ${isOpen && ticket.status === "Active" ? "text-lime" : "text-[#c9d6cf]"}`}
            >
              {t(status)}
            </Text>
          </View>
        </View>

        <View className="gap-4 rounded-3xl bg-surface p-5">
          {profile && (
            <View className="flex-row items-center gap-3">
              <View className="h-12 w-12 items-center justify-center rounded-full bg-surface-muted">
                <Text className="font-body-bold text-lg text-ink">{profile.name.slice(0, 1)}</Text>
              </View>
              <View className="flex-1">
                <Text className="font-body-bold text-lg leading-6 text-ink">{profile.name}</Text>
                <Text className="font-body text-sm text-text-secondary">
                  {t(`profile.positions.${profile.position}`)}
                </Text>
              </View>
            </View>
          )}
          {content()}
        </View>

        <View className="rounded-2xl bg-[#1f3a2e] px-4 py-1">
          <Row title={t("ticket.match")} value={dayLabel(ticket.startsAt)} />
          <Row title={t("ticket.field")} value={`${ticket.complexName} · ${ticket.fieldName}`} />
          <Row
            title={t(ticket.enteredAt ? "ticket.entered" : "ticket.entry")}
            value={
              ticket.enteredAt
                ? bakuTime(ticket.enteredAt)
                : `${bakuTime(ticket.opensAt)} – ${bakuTime(ticket.validUntil)}`
            }
            isLast
          />
        </View>
        {isOpen && ticket.status === "Active" && (
          <Text className="text-center font-body text-xs text-[#c9d6cf]">
            {t(ticket.enteredAt ? "ticket.enteredHint" : "ticket.hint")}
          </Text>
        )}
      </ScrollView>

      <View
        className="flex-row gap-2 border-t border-[#2b4a3c] px-5 pt-3.5"
        style={{ paddingBottom: Math.max(bottom, 16) }}
      >
        {field && (
          <View className="flex-1">
            <Button
              variant="dark"
              icon="location"
              title={t("ticket.route")}
              onPress={() =>
                Linking.openURL(
                  `https://www.google.com/maps/dir/?api=1&destination=${field.latitude},${field.longitude}`,
                )
              }
            />
          </View>
        )}
        {/* The browser cannot change the brightness. */}
        {isOpen && ticket.code && Platform.OS !== "web" && (
          <View className="flex-1">
            <BrightnessButton />
          </View>
        )}
      </View>
    </View>
  );
}

function Message({ icon, title, text }: { icon: "clock" | "lock"; title?: string; text: string }) {
  return (
    <View className="items-center gap-3 py-8">
      <View className="h-[72px] w-[72px] items-center justify-center rounded-full bg-surface-muted">
        <Icon name={icon} size={32} />
      </View>
      {title && (
        <Text className="text-center font-body-bold text-lg leading-6 text-ink">{title}</Text>
      )}
      <Text className="text-center font-body text-sm text-text-secondary">{text}</Text>
    </View>
  );
}

function Row({ title, value, isLast }: { title: string; value: string; isLast?: boolean }) {
  return (
    <View
      className={`flex-row items-center justify-between gap-3 py-3 ${isLast ? "" : "border-b border-[#2b4a3c]"}`}
    >
      <Text className="font-body text-sm text-[#c9d6cf]">{title}</Text>
      <Text
        className={`flex-1 text-right font-body-bold text-sm ${isLast ? "text-lime" : "text-surface"}`}
      >
        {value}
      </Text>
    </View>
  );
}
