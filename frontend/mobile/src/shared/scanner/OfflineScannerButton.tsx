import { useTranslation } from "react-i18next";
import { useDispatch } from "react-redux";
import { Button } from "@/shared/ui/Button";
import { openedOffline, useOffline } from "./offlineSlice";

// The app was started without internet: the scanner can still work with the saved list.
export function OfflineScannerButton() {
  const { t } = useTranslation();
  const dispatch = useDispatch();
  const { day } = useOffline();
  if (!day) return null;

  return (
    <Button
      variant="outline"
      icon="scan"
      title={`${t("scanner.title")} · ${day.day.complexName}`}
      onPress={() => dispatch(openedOffline())}
    />
  );
}
