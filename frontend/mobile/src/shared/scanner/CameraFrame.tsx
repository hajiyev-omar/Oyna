import { CameraView, type PermissionResponse } from "expo-camera";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Linking, StyleSheet, Text, View } from "react-native";
import { Button } from "@/shared/ui/Button";

interface Props {
  isOn: boolean;
  // null while the phone has not answered yet
  permission: PermissionResponse | null;
  onAskPermission: () => void;
  hasTorch: boolean;
  // Not given while a code is being checked.
  onScan?: (text: string) => void;
  // A message over the picture.
  children?: ReactNode;
}

const corners = [
  "left-0 top-0 rounded-tl-2xl border-l-4 border-t-4",
  "right-0 top-0 rounded-tr-2xl border-r-4 border-t-4",
  "bottom-0 left-0 rounded-bl-2xl border-b-4 border-l-4",
  "bottom-0 right-0 rounded-br-2xl border-b-4 border-r-4",
];

export function CameraFrame({
  isOn,
  permission,
  onAskPermission,
  hasTorch,
  onScan,
  children,
}: Props) {
  const { t } = useTranslation();

  return (
    <View className="mx-5 mt-1 flex-1 items-center justify-center overflow-hidden rounded-3xl bg-[#13251c]">
      {permission?.granted && (
        <>
          {isOn && (
            <CameraView
              style={StyleSheet.absoluteFill}
              enableTorch={hasTorch}
              barcodeScannerSettings={{ barcodeTypes: ["qr"] }}
              onBarcodeScanned={onScan && (({ data }) => onScan(data))}
            />
          )}
          <View pointerEvents="none" className="h-[248px] w-[248px] justify-center">
            {corners.map((corner) => (
              <View key={corner} className={`absolute h-11 w-11 border-lime ${corner}`} />
            ))}
            <View className="mx-5 h-0.5 bg-lime opacity-80" />
          </View>
          <Text
            pointerEvents="none"
            className="absolute inset-x-3 bottom-3 rounded-xl bg-night/70 px-3 py-2 text-center font-body text-base text-surface"
          >
            {t("scanner.frameHint")}
          </Text>
        </>
      )}
      {permission && !permission.granted && (
        <View className="gap-4 px-6">
          <Text className="text-center font-body text-base text-surface">
            {t("scanner.cameraNeeded")}
          </Text>
          {/* After a refusal the phone does not ask again, only the settings help. */}
          <Button
            variant="lime"
            icon="camera"
            title={t(permission.canAskAgain ? "scanner.allowCamera" : "scanner.openSettings")}
            onPress={() => (permission.canAskAgain ? onAskPermission() : Linking.openSettings())}
          />
        </View>
      )}
      <View className="absolute inset-x-3 top-3 gap-2">{children}</View>
    </View>
  );
}
