import * as ImagePicker from "expo-image-picker";
import { router } from "expo-router";
import { useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Image, Pressable, Text, TextInput, View } from "react-native";
import {
  experiences,
  positions,
  useCreateProfileMutation,
  useUpdateProfileMutation,
  useUploadPhotoMutation,
  type NewProfile,
} from "@/shared/api/profileApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { districts } from "@/shared/lib/districts";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { RadioCard } from "@/shared/ui/RadioCard";
import { Screen } from "@/shared/ui/Screen";
import { Select } from "@/shared/ui/Select";

export default function ProfileScreen() {
  const { t } = useTranslation();
  const [photo, setPhoto] = useState<ImagePicker.ImagePickerAsset>();
  const [name, setName] = useState("");
  const [position, setPosition] = useState<NewProfile["position"]>();
  const [district, setDistrict] = useState("");
  const [experience, setExperience] = useState<NewProfile["experience"]>();
  const [createProfile, creation] = useCreateProfileMutation();
  const [updateProfile, update] = useUpdateProfileMutation();
  const [uploadPhoto, upload] = useUploadPhotoMutation();

  const isLoading = creation.isLoading || update.isLoading || upload.isLoading;
  const isFilled = name.trim().length > 1 && position && district && experience;

  async function takePhoto() {
    const { granted } = await ImagePicker.requestCameraPermissionsAsync();
    if (!granted) return;
    const result = await ImagePicker.launchCameraAsync({
      cameraType: ImagePicker.CameraType.front,
      allowsEditing: true,
      aspect: [1, 1],
      quality: 0.7,
    });
    if (!result.canceled) setPhoto(result.assets[0]);
  }

  async function save() {
    if (!position || !experience) return;
    const form = { name: name.trim(), position, district };

    // The user can come back here after the profile was created, then we only change it.
    const saved = creation.isSuccess
      ? await updateProfile(form)
      : await createProfile({ ...form, experience });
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
        <Button title={t("common.continue")} disabled={!isFilled || isLoading} onPress={save} />
      }
    >
      <Text className="font-body text-xs text-text-secondary">{t("common.step", { step: 1 })}</Text>
      <Text className="mb-3 font-heading text-2xl text-ink">{t("profile.title")}</Text>

      <View className="gap-4">
        <View className="flex-row items-center gap-4">
          <View className="h-[88px] w-[88px] items-center justify-center overflow-hidden rounded-full border-2 border-dashed border-input-strong bg-surface-muted">
            {photo ? (
              <Image source={{ uri: photo.uri }} className="h-full w-full" />
            ) : (
              <Icon name="camera" size={26} color="#4d5b54" />
            )}
          </View>
          <View className="flex-1 items-start gap-1">
            <Text className="font-body-bold text-base text-ink">{t("profile.photo")}</Text>
            <Text className="font-body text-sm text-text-secondary">{t("profile.photoHint")}</Text>
            <Pressable
              accessibilityRole="button"
              onPress={takePhoto}
              className="h-11 flex-row items-center gap-2 rounded-xl border border-ink bg-surface px-4"
            >
              <Icon name="camera" size={18} />
              <Text className="font-body-bold text-sm text-ink">{t("profile.takePhoto")}</Text>
            </Pressable>
          </View>
        </View>

        <Field label={t("profile.name")}>
          <TextInput
            accessibilityLabel={t("profile.name")}
            autoComplete="name"
            maxLength={40}
            placeholder={t("profile.namePlaceholder")}
            placeholderTextColor="#4d5b54"
            value={name}
            onChangeText={setName}
            className="h-[52px] rounded-xl border border-border bg-surface px-3.5 font-body text-[16px] text-ink"
          />
        </Field>

        <Field label={t("profile.position")}>
          <View className="flex-row flex-wrap gap-2">
            {positions.map((item) => (
              <Pressable
                key={item}
                accessibilityRole="radio"
                accessibilityState={{ checked: item === position }}
                hitSlop={4}
                onPress={() => setPosition(item)}
                className={`h-9 justify-center rounded-full border px-3.5 ${item === position ? "border-ink bg-ink" : "border-border bg-surface"}`}
              >
                <Text
                  className={`font-body text-sm ${item === position ? "text-surface" : "text-ink"}`}
                >
                  {t(`profile.positions.${item}`)}
                </Text>
              </Pressable>
            ))}
          </View>
        </Field>

        <Field label={t("profile.district")}>
          <Select
            label={t("profile.district")}
            placeholder={t("profile.districtPlaceholder")}
            options={districts}
            value={district}
            onChange={setDistrict}
          />
        </Field>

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

function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <View className="gap-1.5">
      <Text className="font-body-bold text-sm text-ink">{label}</Text>
      {children}
    </View>
  );
}
