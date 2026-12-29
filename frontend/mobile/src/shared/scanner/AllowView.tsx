import { useTranslation } from "react-i18next";
import { ActivityIndicator, Image, Text, View } from "react-native";
import {
  getRefusal,
  useConfirmEntryMutation,
  useGetEntryPhotoQuery,
  useRejectEntryMutation,
  type CheckIn,
  type Refusal,
} from "@/shared/api/scannerApi";
import { bakuTime } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { ResultHeader } from "./ResultHeader";
import { DarkRow, ErrorBox, ScannerScreen } from "./ScannerScreen";

interface Props {
  checkIn: CheckIn;
  onEntered: () => void;
  onRejected: () => void;
  onRefused: (refusal: Refusal) => void;
}

// S-02: the code is right, the staff compare the face with the photo.
export function AllowView({ checkIn, onEntered, onRejected, onRefused }: Props) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { player, matchId, side } = checkIn;
  const photo = useGetEntryPhotoQuery({ matchId, playerId: player.id }, { skip: !player.hasPhoto });
  const [confirm, confirmation] = useConfirmEntryMutation();
  const [reject, rejection] = useRejectEntryMutation();
  const isLoading = confirmation.isLoading || rejection.isLoading;

  async function decide(action: typeof confirm | typeof reject, onDone: () => void) {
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
      <ErrorBox error={confirmation.error ?? rejection.error} />
      <View className="h-[300px] items-center justify-center overflow-hidden rounded-3xl bg-night-surface">
        {photo.data ? (
          <Image
            accessibilityLabel={t("scanner.photo")}
            source={{ uri: photo.data }}
            resizeMode="contain"
            className="h-full w-full"
          />
        ) : photo.isFetching ? (
          <ActivityIndicator color="#b8e94a" />
        ) : (
          <View className="h-40 w-40 items-center justify-center rounded-full bg-night-border">
            <Text className="font-body-bold text-[64px] text-surface">
              {player.name.slice(0, 1)}
            </Text>
          </View>
        )}
        <View className="absolute bottom-4 left-4 h-7 justify-center rounded-lg bg-night/70 px-2.5">
          <Text className="font-body text-xs text-on-night">
            {t(photo.error ? "scanner.photoFailed" : "scanner.photo")}
          </Text>
        </View>
      </View>
      {photo.error && (
        <Button variant="dark" icon="refresh" title={t("common.retry")} onPress={photo.refetch} />
      )}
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
