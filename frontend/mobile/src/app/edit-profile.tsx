import type { ImagePickerAsset } from "expo-image-picker";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { View } from "react-native";
import {
  useGetMyPhotoQuery,
  useGetProfileQuery,
  useUpdateProfileMutation,
  useUploadPhotoMutation,
  type Profile,
} from "@/shared/api/profileApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PhotoField } from "@/shared/profile/PhotoField";
import { ProfileFields, toProfileForm, type ProfileDraft } from "@/shared/profile/ProfileFields";
import { Button } from "@/shared/ui/Button";
import { LoadState } from "@/shared/ui/LoadState";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function EditProfileScreen() {
  const { user } = useAuth();
  const { data, error, refetch } = useGetProfileQuery(user?.id ?? "", { skip: !user });

  if (!data) return <LoadState error={error} onRetry={refetch} />;
  return <EditProfile profile={data} />;
}

function EditProfile({ profile }: { profile: Profile }) {
  const { t } = useTranslation();
  const [form, setForm] = useState<ProfileDraft>({
    name: profile.name,
    position: profile.position,
    district: profile.district,
  });
  const [photo, setPhoto] = useState<ImagePickerAsset>();
  const { data: savedPhoto } = useGetMyPhotoQuery(
    { userId: profile.id, photoUpdatedAt: profile.photoUpdatedAt ?? "" },
    { skip: !profile.photoUpdatedAt },
  );
  const [updateProfile, update] = useUpdateProfileMutation();
  const [uploadPhoto, upload] = useUploadPhotoMutation();

  const ready = toProfileForm(form);
  const isChanged =
    form.name.trim() !== profile.name ||
    form.position !== profile.position ||
    form.district !== profile.district;

  async function save() {
    if (!ready) return;
    if (isChanged) {
      const { error } = await updateProfile(ready);
      if (error) return;
    }
    if (photo) {
      const { error } = await uploadPhoto(photo);
      if (error) return;
    }
    goBack();
  }

  return (
    <Screen
      footer={
        <Button
          title={t("account.save")}
          disabled={!ready || (!isChanged && !photo) || update.isLoading || upload.isLoading}
          onPress={save}
        />
      }
    >
      <ScreenHeader title={t("account.edit")} />
      <View className="gap-4">
        <PhotoField uri={photo?.uri ?? savedPhoto} onTaken={setPhoto} />
        <ProfileFields value={form} onChange={setForm} />
        <ErrorText error={update.error ?? upload.error} />
      </View>
    </Screen>
  );
}
