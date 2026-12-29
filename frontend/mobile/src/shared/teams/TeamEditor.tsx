import { uuid } from "expo";
import type { ImagePickerAsset } from "expo-image-picker";
import { router } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Image, Pressable, Text, TextInput, View } from "react-native";

import {
  joinPolicies,
  teamFormats,
  useCreateTeamMutation,
  useGetTeamLogoQuery,
  useUpdateTeamMutation,
  useUploadTeamLogoMutation,
  type Team,
  type TeamForm,
} from "@/shared/api/teamsApi";
import type { Problem } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { districts } from "@/shared/lib/districts";
import { pickLogo } from "@/shared/lib/pickFiles";
import { Field } from "@/shared/profile/ProfileFields";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Segments } from "@/shared/ui/Segments";
import { Select } from "@/shared/ui/Select";

interface Props {
  // Without it the form creates a new team.
  team?: Team;
  initial: TeamForm;
}

// M-30, and the same form to change a team
export function TeamEditor({ team, initial }: Props) {
  const { t } = useTranslation();
  const [form, setForm] = useState(initial);
  const [logo, setLogo] = useState<ImagePickerAsset>();
  // One id for the form: a repeat after a lost answer does not create a second team.
  const [requestId] = useState(() => uuid.v4());
  const { data: savedLogo } = useGetTeamLogoQuery(
    { teamId: team?.id ?? "", logoUpdatedAt: team?.logoUpdatedAt ?? "" },
    { skip: !team?.logoUpdatedAt },
  );
  const [createTeam, creation] = useCreateTeamMutation();
  const [updateTeam, update] = useUpdateTeamMutation();
  const [uploadLogo, upload] = useUploadTeamLogoMutation();

  const ready = { ...form, name: form.name.trim() };
  const isChanged =
    ready.name !== initial.name ||
    ready.district !== initial.district ||
    ready.format !== initial.format ||
    ready.joinPolicy !== initial.joinPolicy;
  const isFilled = ready.name.length > 1 && !!ready.district;
  const isLoading = creation.isLoading || update.isLoading || upload.isLoading;

  const saveError = creation.error ?? update.error;
  const isBadName =
    !!saveError &&
    "status" in saveError &&
    (saveError.data as Problem | undefined)?.code === "Validation.Name";

  async function save() {
    upload.reset();
    let teamId = team?.id;
    if (!teamId) {
      const { data } = await createTeam({ ...ready, requestId });
      if (!data) return;
      teamId = data.id;
    } else if (isChanged) {
      const { error } = await updateTeam({ ...ready, id: teamId });
      if (error) return;
    }
    if (logo) {
      const { error } = await uploadLogo({ teamId, logo });
      if (error) return;
    }
    if (team) goBack();
    else router.replace({ pathname: "/teams/[id]", params: { id: teamId } });
  }

  async function chooseLogo() {
    const chosen = await pickLogo();
    if (!chosen) return;
    setLogo(chosen);
    upload.reset();
  }

  const logoUri = logo?.uri ?? savedLogo;

  return (
    <Screen
      footer={
        <Button
          title={t(team ? "account.save" : "teams.createButton")}
          disabled={!isFilled || isLoading || (!!team && !isChanged && !logo)}
          onPress={save}
        />
      }
    >
      <ScreenHeader title={t(team ? "teams.edit" : "teams.newTeam")} />
      <View className="gap-4">
        <View className="flex-row items-center gap-4">
          <View className="h-[88px] w-[88px] items-center justify-center overflow-hidden rounded-3xl border-2 border-dashed border-input-strong bg-surface-muted">
            {logoUri ? (
              <Image source={{ uri: logoUri }} className="h-full w-full" />
            ) : (
              <Icon name="image" size={26} color="#4d5b54" />
            )}
          </View>
          <View className="flex-1 items-start gap-1">
            <Text className="font-body-bold text-base text-ink">{t("teams.logo")}</Text>
            <Text className="font-body text-sm text-text-secondary">{t("teams.logoHint")}</Text>
            <Pressable
              accessibilityRole="button"
              onPress={chooseLogo}
              className="h-11 flex-row items-center gap-2 rounded-xl border border-ink bg-surface px-4 active:opacity-80"
            >
              <Icon name="upload" size={18} />
              <Text className="font-body-bold text-sm text-ink">{t("teams.upload")}</Text>
            </Pressable>
          </View>
        </View>

        <Field label={t("teams.name")}>
          <TextInput
            accessibilityLabel={t("teams.name")}
            maxLength={40}
            placeholder={t("teams.namePlaceholder")}
            placeholderTextColor="#4d5b54"
            value={form.name}
            onChangeText={(name) => setForm({ ...form, name })}
            className="h-[52px] rounded-xl border border-border bg-surface px-3.5 font-body text-[16px] text-ink"
          />
          <Text
            className={`font-body text-xs ${isBadName ? "text-danger" : "text-text-secondary"}`}
          >
            {t(isBadName ? "teams.nameRule" : "teams.nameHint")}
          </Text>
        </Field>

        <Field label={t("profile.district")}>
          <Select
            label={t("profile.district")}
            placeholder={t("profile.districtPlaceholder")}
            options={districts}
            value={form.district}
            onChange={(district) => setForm({ ...form, district })}
          />
        </Field>

        <Field label={t("teams.format")}>
          <Segments
            options={teamFormats.map((value) => ({ value, title: value.replace("x", "×") }))}
            value={form.format}
            onChange={(format) => setForm({ ...form, format })}
          />
        </Field>

        <Field label={t("teams.whoJoins")}>
          <Segments
            options={joinPolicies.map((value) => ({ value, title: t(`teams.policies.${value}`) }))}
            value={form.joinPolicy}
            onChange={(joinPolicy) => setForm({ ...form, joinPolicy })}
          />
        </Field>

        {!isBadName && <ErrorText error={saveError} />}
        <ErrorText error={upload.error} />
        {!team && upload.error && <Note tone="info">{t("teams.createdWithoutLogo")}</Note>}
      </View>
    </Screen>
  );
}
