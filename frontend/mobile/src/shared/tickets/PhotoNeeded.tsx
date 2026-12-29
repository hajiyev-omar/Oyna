import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useUploadPhotoMutation } from "@/shared/api/profileApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { takePhoto } from "@/shared/lib/takePhoto";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";

// Staff compare the player with the photo, so without it the ticket has no code.
export function PhotoNeeded() {
  const { t } = useTranslation();
  const [uploadPhoto, { isLoading, error }] = useUploadPhotoMutation();

  async function addPhoto() {
    const photo = await takePhoto();
    // The ticket is read again after the upload.
    if (photo) await uploadPhoto(photo);
  }

  return (
    <View className="gap-3">
      <View className="h-[72px] w-[72px] items-center justify-center self-center rounded-full bg-warning-soft">
        <Icon name="camera" size={32} color="#3a2a05" />
      </View>
      <Text className="text-center font-body-bold text-lg leading-6 text-ink">
        {t("ticket.photoNeeded")}
      </Text>
      <Text className="text-center font-body text-sm text-text-secondary">
        {t("ticket.photoHint")}
      </Text>
      <ErrorText error={error} />
      <Button
        icon="camera"
        title={t("profile.takePhoto")}
        disabled={isLoading}
        onPress={addPhoto}
      />
    </View>
  );
}
