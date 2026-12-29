import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, TextInput, View } from "react-native";
import { positions, type ProfileForm } from "@/shared/api/profileApi";
import { districts } from "@/shared/lib/districts";
import { Select } from "@/shared/ui/Select";

// The position is empty until the player chooses it.
export type ProfileDraft = Omit<ProfileForm, "position"> & Partial<Pick<ProfileForm, "position">>;

// undefined while something is not filled in.
export function toProfileForm({ name, position, district }: ProfileDraft): ProfileForm | undefined {
  const trimmed = name.trim();
  if (trimmed.length < 2 || !position || !district) return undefined;
  return { name: trimmed, position, district };
}

interface Props {
  value: ProfileDraft;
  onChange: (value: ProfileDraft) => void;
}

export function ProfileFields({ value, onChange }: Props) {
  const { t } = useTranslation();

  return (
    <>
      <Field label={t("profile.name")}>
        <TextInput
          accessibilityLabel={t("profile.name")}
          autoComplete="name"
          maxLength={40}
          placeholder={t("profile.namePlaceholder")}
          placeholderTextColor="#4d5b54"
          value={value.name}
          onChangeText={(name) => onChange({ ...value, name })}
          className="h-[52px] rounded-xl border border-border bg-surface px-3.5 font-body text-[16px] text-ink"
        />
      </Field>

      <Field label={t("profile.position")}>
        <View className="flex-row flex-wrap gap-2">
          {positions.map((item) => (
            <Pressable
              key={item}
              accessibilityRole="radio"
              accessibilityState={{ checked: item === value.position }}
              hitSlop={4}
              onPress={() => onChange({ ...value, position: item })}
              className={`h-9 justify-center rounded-full border px-3.5 ${item === value.position ? "border-ink bg-ink" : "border-border bg-surface"}`}
            >
              <Text
                className={`font-body text-sm ${item === value.position ? "text-surface" : "text-ink"}`}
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
          value={value.district}
          onChange={(district) => onChange({ ...value, district })}
        />
      </Field>
    </>
  );
}

export function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <View className="gap-1.5">
      <Text className="font-body-bold text-sm text-ink">{label}</Text>
      {children}
    </View>
  );
}
