import { useTranslation } from "react-i18next";
import { View } from "react-native";
import { useDispatch } from "react-redux";
import { bakuTime } from "@/shared/lib/format";
import { Button } from "@/shared/ui/Button";
import { Note } from "@/shared/ui/Note";
import { refusedSeen, useOffline } from "./offlineSlice";
import type { SavedDay } from "./savedWork";

interface Props {
  isOffline: boolean;
  saved: SavedDay | null;
  unsentCount: number;
}

// S-01b: there is no internet, and what happens to the entries.
export function OfflineNotes({ isOffline, saved, unsentCount }: Props) {
  const { t } = useTranslation();
  const dispatch = useDispatch();
  const { refused } = useOffline();
  if (!isOffline && unsentCount === 0 && refused.length === 0) return null;

  return (
    <View className="gap-2">
      {isOffline && (
        <Note tone="warning" icon="offline">
          {saved
            ? t("scanner.offline", { time: bakuTime(saved.day.serverTime) })
            : t("scanner.offlineNoList")}
          {unsentCount > 0 && ` ${t("scanner.unsent", { value: unsentCount })}`}
        </Note>
      )}
      {!isOffline && unsentCount > 0 && (
        <Note tone="info">{t("scanner.sending", { value: unsentCount })}</Note>
      )}
      {refused.length > 0 && (
        <>
          <Note tone="danger">
            {[
              t("scanner.refusedEntries"),
              ...refused.map(
                ({ playerName, code }) =>
                  `${playerName}: ${t([`scanner.reasons.${code.replace("Access.", "")}`, `errors.${code}`, "errors.Client.Unknown"])}`,
              ),
            ].join("\n")}
          </Note>
          <Button
            variant="outline"
            title={t("scanner.understood")}
            onPress={() => dispatch(refusedSeen())}
          />
        </>
      )}
    </View>
  );
}
