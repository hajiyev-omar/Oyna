import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { getRefusal, useReadmitMutation, type Refusal } from "@/shared/api/scannerApi";
import { bakuTime } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { ResultHeader } from "./ResultHeader";
import { ErrorBox, ScannerScreen } from "./ScannerScreen";

interface Props {
  refusal: Refusal;
  // Given when the code was checked without internet.
  onLetInOffline?: () => Promise<void>;
  onReadmitted: (name: string) => void;
  onRefused: (refusal: Refusal) => void;
  onBack: () => void;
}

// S-03: the player is not let in, with the reason.
export function RefusedView({ refusal, onLetInOffline, onReadmitted, onRefused, onBack }: Props) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const [refusedAt] = useState(() => new Date().toISOString());
  const [readmit, { isLoading, error }] = useReadmitMutation();
  const { code, player, checkInId } = refusal;

  // Only the reasons that have something to add.
  const details =
    code === "Access.TicketUsed" && refusal.enteredAt
      ? [t("scanner.enteredAt", { time: bakuTime(refusal.enteredAt) }), refusal.fieldName]
          .filter(Boolean)
          .join(" · ")
      : code === "Access.TooEarly" && refusal.opensAt
        ? t("scanner.opensAt", { time: bakuTime(refusal.opensAt) })
        : code === "Access.WrongDay" && refusal.startsAt
          ? t("scanner.matchAt", { time: dayLabel(refusal.startsAt) })
          : undefined;

  async function letInAgain() {
    if (onLetInOffline) {
      await onLetInOffline();
      return onReadmitted(player?.name ?? "");
    }
    if (!checkInId) return;
    const result = await readmit(checkInId);
    if (!result.error) return onReadmitted(player?.name ?? "");
    const next = getRefusal(result.error);
    if (next) onRefused(next);
  }

  return (
    <ScannerScreen
      header={
        <ResultHeader
          isAllowed={false}
          title={t("scanner.deny")}
          subtitle={`${t("scanner.codeRefused")} · ${bakuTime(refusedAt)}`}
        />
      }
      footer={
        <Button variant="lime" icon="scan" title={t("scanner.backToScanner")} onPress={onBack} />
      }
    >
      <View className="gap-2.5 rounded-2xl bg-night-surface p-4">
        <Text className="font-body-bold text-xs uppercase text-on-night">{t("ticket.reason")}</Text>
        <Text className="font-body-bold text-[22px] leading-7 text-surface">
          {t([`scanner.reasons.${code.replace("Access.", "")}`, "errors.Client.Unknown"])}
        </Text>
        {player ? (
          <View className="flex-row items-center gap-3">
            <View className="h-12 w-12 items-center justify-center rounded-full bg-night-border">
              <Text className="font-body-bold text-lg text-surface">{player.name.slice(0, 1)}</Text>
            </View>
            <View className="flex-1">
              <Text className="font-body-bold text-base text-surface">{player.name}</Text>
              {details && <Text className="font-body text-sm text-on-night">{details}</Text>}
            </View>
          </View>
        ) : (
          details && <Text className="font-body text-sm text-on-night">{details}</Text>
        )}
        <ErrorBox error={error} />
        {code === "Access.TicketUsed" && (checkInId || onLetInOffline) && (
          <Button
            variant="dark"
            title={t("scanner.letInAgain")}
            disabled={isLoading}
            onPress={letInAgain}
          />
        )}
      </View>
    </ScannerScreen>
  );
}
