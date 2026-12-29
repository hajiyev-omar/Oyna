import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import {
  getRefusal,
  useConfirmEntryMutation,
  useRejectEntryMutation,
  type CheckIn,
  type Refusal,
} from "@/shared/api/scannerApi";
import { bakuTime } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { EntryPhoto } from "./EntryPhoto";
import { ResultHeader } from "./ResultHeader";
import { DarkRow, ErrorBox, ScannerScreen } from "./ScannerScreen";

interface Props {
  checkIn: CheckIn;
  // Given when there is no internet: the entry is saved on the phone.
  onLetInOffline?: () => Promise<void>;
  onEntered: () => void;
  onRejected: () => void;
  onRefused: (refusal: Refusal) => void;
}

// S-02: the code is right, the staff compare the face with the photo.
export function AllowView({ checkIn, onLetInOffline, onEntered, onRejected, onRefused }: Props) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { player, matchId, side } = checkIn;
  const [confirm, confirmation] = useConfirmEntryMutation();
  const [reject, rejection] = useRejectEntryMutation();
  const isLoading = confirmation.isLoading || rejection.isLoading;

  async function decide(action: typeof confirm | typeof reject, onDone: () => void) {
    if (onLetInOffline || !checkIn.checkInId) {
      if (action === confirm) await onLetInOffline?.();
      return onDone();
    }
    const { error } = await action(checkIn.checkInId);
    if (!error) return onDone();
    // For example, another scanner was faster.
    const refusal = getRefusal(error);
    if (refusal) onRefused(refusal);
  }

  return (
    <ScannerScreen
      header={
        <ResultHeader
          isAllowed
          title={t("scanner.allow")}
          subtitle={`${t("scanner.codeRight")} · ${bakuTime(checkIn.scannedAt)}`}
        />
      }
      footer={
        <>
          <Button
            variant="lime"
            title={t("scanner.letIn")}
            disabled={isLoading}
            onPress={() => decide(confirm, onEntered)}
          />
          <Button
            variant="dark"
            title={t("scanner.notThem")}
            disabled={isLoading}
            onPress={() => decide(reject, onRejected)}
          />
        </>
      }
    >
      {!onLetInOffline && <ErrorBox error={confirmation.error ?? rejection.error} />}
      <EntryPhoto matchId={matchId} player={player} tone="dark" isOffline={!!onLetInOffline} />
      <Text className="font-body-bold text-[28px] leading-9 text-surface">{player.name}</Text>
      <Text className="font-body text-base text-on-night">{t("scanner.compare")}</Text>
      <View className="rounded-2xl bg-night-surface px-4 py-1">
        <DarkRow title={t("ticket.match")} value={dayLabel(checkIn.startsAt)} />
        <DarkRow title={t("ticket.field")} value={checkIn.fieldName} isLast={!side} />
        {side && <DarkRow title={t("scanner.side")} value={t(`split.side${side}`)} isLast />}
      </View>
    </ScannerScreen>
  );
}
