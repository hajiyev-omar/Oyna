import * as Brightness from "expo-brightness";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Platform } from "react-native";
import { Button } from "@/shared/ui/Button";

// Makes the screen as bright as possible for the camera, only while the ticket is open.
export function BrightnessButton() {
  const { t } = useTranslation();
  const [isBright, setIsBright] = useState(false);
  const before = useRef<number>(undefined);

  async function restore() {
    if (before.current === undefined) return;
    const value = before.current;
    before.current = undefined;
    // Android can go back to the brightness of the system, iOS only to a number.
    if (Platform.OS === "android") await Brightness.restoreSystemBrightnessAsync();
    else await Brightness.setBrightnessAsync(value);
  }

  useEffect(
    () => () => {
      restore().catch(() => {});
    },
    [],
  );

  async function toggle() {
    if (isBright) {
      await restore();
    } else {
      before.current = await Brightness.getBrightnessAsync();
      await Brightness.setBrightnessAsync(1);
    }
    setIsBright(!isBright);
  }

  return (
    <Button
      variant="lime"
      icon="sun"
      title={t(isBright ? "ticket.usualBrightness" : "ticket.brightness")}
      onPress={() => {
        toggle().catch(() => {});
      }}
    />
  );
}
