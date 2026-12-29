import type { ImagePickerAsset } from "expo-image-picker";
import { router } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import {
  experiences,
  useCreateProfileMutation,
  useUpdateProfileMutation,
  useUploadPhotoMutation,
  type NewProfile,
} from "@/shared/api/profileApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PhotoField } from "@/shared/profile/PhotoField";
import {
  Field,
  ProfileFields,
  toProfileForm,
  type ProfileDraft,
} from "@/shared/profile/ProfileFields";
import { Button } from "@/shared/ui/Button";
import { RadioCard } from "@/shared/ui/RadioCard";
import { Screen } from "@/shared/ui/Screen";

export default function ProfileScreen() {
  const { t } = useTranslation();
  const [photo, setPhoto] = useState<ImagePickerAsset>();
  const [form, setForm] = useState<ProfileDraft>({ name: "", district: "" });
  const [experience, setExperience] = useState<NewProfile["experience"]>();
  const [createProfile, creation] = useCreateProfileMutation();
  const [updateProfile, update] = useUpdateProfileMutation();
  const [uploadPhoto, upload] = useUploadPhotoMutation();

  const isLoading = creation.isLoading || update.isLoading || upload.isLoading;
  const ready = toProfileForm(form);

  async function save() {
    if (!ready || !experience) return;

    // The user can come back here after the profile was created, then we only change it.
    const saved = creation.isSuccess
      ? await updateProfile(ready)
      : await createProfile({ ...ready, experience });
    if (saved.error) return;

    if (photo) {
      const uploaded = await uploadPhoto(photo);
      if (uploaded.error) return;
    }
    router.push("/permissions");
  }

  return (
    <Screen
      footer={
        <Button
          title={t("common.continue")}
          disabled={!ready || !experience || isLoading}
          onPress={save}
        />
      }
    >
      <Text className="font-body text-xs text-text-secondary">{t("common.step", { step: 1 })}</Text>
      <Text className="mb-3 font-heading text-2xl text-ink">{t("profile.title")}</Text>

      <View className="gap-4">
        <PhotoField uri={photo?.uri} onTaken={setPhoto} />

        <ProfileFields value={form} onChange={setForm} />

        <Field label={t("profile.experience")}>
          <Text className="font-body text-xs text-text-secondary">
            {t("profile.experienceHint")}
          </Text>
          {experiences.map((item) => (
            <RadioCard
              key={item}
              title={t(`profile.experiences.${item}.title`)}
              text={t(`profile.experiences.${item}.text`)}
              selected={item === experience}
              onPress={() => setExperience(item)}
            />
          ))}
        </Field>
        <ErrorText error={creation.error ?? update.error ?? upload.error} />
      </View>
    </Screen>
  );
}
