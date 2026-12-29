import { uuid } from "expo";
import { useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, TextInput, View } from "react-native";
import { useDispatch } from "react-redux";
import {
  getRefusal,
  manualReasons,
  useEnterByHandMutation,
  type ManualReason,
} from "@/shared/api/scannerApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { bakuTime } from "@/shared/lib/format";
import { EntryPhoto } from "@/shared/scanner/EntryPhoto";
import { addOfflineEntry } from "@/shared/scanner/offlineWork";
import { serverTimeNow } from "@/shared/scanner/savedWork";
import { useScannerDay } from "@/shared/scanner/useScannerDay";
import { Button } from "@/shared/ui/Button";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Select } from "@/shared/ui/Select";
import type { AppDispatch } from "@/store/store";

const MIN_COMMENT = 5;

// S-04b: letting a player in without a code.
export default function ManualEntryScreen() {
  const { t } = useTranslation();
  const params = useLocalSearchParams<{ complexId: string; matchId: string; playerId: string }>();
  const { complexId, matchId, playerId } = params;
  const dispatch = useDispatch<AppDispatch>();
  const { day, saved, isOffline, error: dayError, refetch } = useScannerDay(complexId);
  const [enter, { isLoading, error }] = useEnterByHandMutation();
  const [reason, setReason] = useState<ManualReason>();
  const [comment, setComment] = useState("");
  // The same until the form is changed: after a lost connection it is a repeat, not a second entry.
  const [requestId, setRequestId] = useState(() => uuid.v4());

  const match = day?.matches.find(({ id }) => id === matchId);
  const player = match?.players.find(({ id }) => id === playerId);
  if (!match || !player) {
    // The player has left the match, or the match is cancelled.
    const gone = day && { status: 404, data: { code: "Access.PlayerNotInMatch" } };
    return <LoadState error={dayError ?? gone} onRetry={refetch} />;
  }

  const labels = manualReasons.map((value) => t(`scanner.manualReasons.${value}`));
  const text = comment.trim();
  const needsComment = reason === "Other" && text.length < MIN_COMMENT;
  const refusal = getRefusal(error);

  async function letIn() {
    if (!reason) return;
    if (isOffline && saved && player) {
      const enteredAt = serverTimeNow(saved);
      await dispatch(
        addOfflineEntry(
          { matchId, playerId, enteredAt, code: null, reason, comment: text || null },
          player.name,
        ),
      );
      return goBack();
    }
    const result = await enter({ requestId, matchId, playerId, reason, comment: text || null });
    if (!result.error) return goBack();
    if (getRefusal(result.error)) setRequestId(uuid.v4());
  }

  return (
    <Screen
      footer={
        <>
          <Button
            title={t("scanner.letIn")}
            disabled={!reason || needsComment || !!player.enteredAt || isLoading}
            onPress={letIn}
          />
          <Button variant="text" title={t("common.cancel")} onPress={goBack} />
        </>
      }
    >
      <ScreenHeader
        title={t("scanner.byHand")}
        subtitle={`${bakuTime(match.startsAt)} · ${match.fieldName}`}
      />
      <View className="gap-3">
        <EntryPhoto matchId={matchId} player={player} tone="light" isOffline={isOffline} />
        <View className="gap-0.5">
          <Text className="font-body-bold text-xl text-ink">{player.name}</Text>
          <Text className="font-body text-sm text-text-secondary">
            {[
              t("scanner.joined"),
              player.side && t(`split.side${player.side}`),
              t("scanner.compareShort"),
            ]
              .filter(Boolean)
              .join(" · ")}
          </Text>
        </View>

        {player.enteredAt ? (
          <Note tone="success">{t("scanner.enteredAt", { time: bakuTime(player.enteredAt) })}</Note>
        ) : refusal ? (
          <Note tone="danger">
            {t([`scanner.reasons.${refusal.code.replace("Access.", "")}`, "errors.Client.Unknown"])}
          </Note>
        ) : (
          <ErrorText error={error} />
        )}

        <View className="gap-1.5">
          <Text className="font-body-bold text-sm text-ink">{t("ticket.reason")}</Text>
          <Select
            label={t("ticket.reason")}
            placeholder={t("scanner.chooseReason")}
            options={labels}
            value={reason ? t(`scanner.manualReasons.${reason}`) : ""}
            onChange={(label) => {
              setReason(manualReasons[labels.indexOf(label)]);
              setRequestId(uuid.v4());
            }}
          />
        </View>
        <View className="gap-1.5">
          <Text className="font-body-bold text-sm text-ink">{t("scanner.comment")}</Text>
          <TextInput
            accessibilityLabel={t("scanner.comment")}
            maxLength={300}
            placeholder={t(
              reason === "Other" ? "scanner.commentNeeded" : "scanner.commentOptional",
            )}
            placeholderTextColor="#4d5b54"
            value={comment}
            onChangeText={(value) => {
              setComment(value);
              setRequestId(uuid.v4());
            }}
            className="h-[52px] rounded-xl border border-border bg-surface px-3.5 font-body text-[16px] text-ink"
          />
        </View>
        <Note tone="neutral">{t("scanner.manualHint")}</Note>
      </View>
    </Screen>
  );
}
