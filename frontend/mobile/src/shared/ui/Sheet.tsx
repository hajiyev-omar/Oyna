import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Modal, Pressable, ScrollView, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { Button } from "./Button";

interface Props {
  isOpen: boolean;
  onClose: () => void;
  children: ReactNode;
}

// A panel that opens from the bottom of the screen.
export function Sheet({ isOpen, onClose, children }: Props) {
  const { t } = useTranslation();
  const { bottom } = useSafeAreaInsets();

  return (
    <Modal visible={isOpen} transparent animationType="slide" onRequestClose={onClose}>
      <Pressable accessible={false} onPress={onClose} className="flex-1 bg-ink/45" />
      {/* The color of the background is behind the round corners too. */}
      <View className="max-h-[80%] bg-ink/45">
        <View
          className="rounded-t-3xl bg-surface px-5 pt-3"
          style={{ paddingBottom: Math.max(bottom, 16), maxHeight: "100%" }}
        >
          <View className="mb-3 h-1 w-10 self-center rounded-full bg-border" />
          <ScrollView className="flex-shrink flex-grow-0">{children}</ScrollView>
          <Button variant="text" title={t("common.close")} onPress={onClose} />
        </View>
      </View>
    </Modal>
  );
}
