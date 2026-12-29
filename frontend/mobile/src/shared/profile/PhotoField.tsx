import type { ImagePickerAsset } from "expo-image-picker";
import { useTranslation } from "react-i18next";
import { Image, Pressable, Text, View } from "react-native";
import { takePhoto } from "@/shared/lib/takePhoto";
import { Icon } from "@/shared/ui/Icon";

interface Props {
  uri?: string;
  onTaken: (photo: ImagePickerAsset) => void;
}

export function PhotoField({ uri, onTaken }: Props) {
  const { t } = useTranslation();

  async function choosePhoto() {
    const taken = await takePhoto();
    if (taken) onTaken(taken);
  }

  return (
    <View className="flex-row items-center gap-4">
      <View className="h-[88px] w-[88px] items-center justify-center overflow-hidden rounded-full border-2 border-dashed border-input-strong bg-surface-muted">
        {uri ? (
          <Image source={{ uri }} className="h-full w-full" />
        ) : (
          <Icon name="camera" size={26} color="#4d5b54" />
        )}
      </View>
      <View className="flex-1 items-start gap-1">
        <Text className="font-body-bold text-base text-ink">{t("profile.photo")}</Text>
        <Text className="font-body text-sm text-text-secondary">{t("profile.photoHint")}</Text>
        <Pressable
          accessibilityRole="button"
          onPress={choosePhoto}
          className="h-11 flex-row items-center gap-2 rounded-xl border border-ink bg-surface px-4"
        >
          <Icon name="camera" size={18} />
          <Text className="font-body-bold text-sm text-ink">{t("profile.takePhoto")}</Text>
        </Pressable>
      </View>
    </View>
  );
}
