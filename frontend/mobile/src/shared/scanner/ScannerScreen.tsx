import type { SerializedError } from "@reduxjs/toolkit";
import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { StatusBar } from "expo-status-bar";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { KeyboardAvoidingView, Pressable, ScrollView, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Icon, type IconName } from "@/shared/ui/Icon";

interface Props {
  header: ReactNode;
  children: ReactNode;
  footer?: ReactNode;
}

// The dark screen of the staff: it does not blind in the evening.
export function ScannerScreen({ header, children, footer }: Props) {
  const { bottom } = useSafeAreaInsets();

  return (
    <KeyboardAvoidingView behavior="padding" className="flex-1 bg-night">
      <StatusBar style="light" />
      {header}
      <ScrollView
        keyboardShouldPersistTaps="handled"
        contentContainerStyle={{ flexGrow: 1, padding: 20, paddingTop: 12, gap: 12 }}
      >
        {children}
      </ScrollView>
      {footer && (
        <View
          className="gap-2 border-t border-night-border px-5 pt-3.5"
          style={{ paddingBottom: Math.max(bottom, 16) }}
        >
          {footer}
        </View>
      )}
    </KeyboardAvoidingView>
  );
}

interface HeaderProps {
  title: string;
  subtitle: string;
  onBack?: () => void;
  // Something on the right.
  children?: ReactNode;
}

export function ScannerHeader({ title, subtitle, onBack, children }: HeaderProps) {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();

  return (
    <View className="flex-row items-center gap-3 px-5 pb-3" style={{ paddingTop: top + 10 }}>
      {onBack && <RoundButton icon="back" label={t("common.back")} onPress={onBack} />}
      <View className="flex-1">
        <Text numberOfLines={2} className="font-body text-xs uppercase text-on-night">
          {subtitle}
        </Text>
        <Text accessibilityRole="header" className="font-heading text-2xl leading-8 text-surface">
          {title}
        </Text>
      </View>
      {children}
    </View>
  );
}

interface RoundButtonProps {
  icon: IconName;
  label: string;
  onPress: () => void;
  disabled?: boolean;
}

export function RoundButton({ icon, label, onPress, disabled }: RoundButtonProps) {
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={label}
      disabled={disabled}
      onPress={onPress}
      className="h-11 w-11 items-center justify-center rounded-full bg-night-surface active:opacity-80 disabled:opacity-50"
    >
      <Icon name={icon} color="#fcfdfb" />
    </Pressable>
  );
}

// The red text of an error cannot be read on a dark background.
export function ErrorBox({ error }: { error?: FetchBaseQueryError | SerializedError }) {
  if (!error) return null;
  return (
    <View className="rounded-xl bg-danger-soft px-3.5 py-3">
      <ErrorText error={error} />
    </View>
  );
}

export function DarkRow(props: { title: string; value: string; isLast?: boolean }) {
  return (
    <View
      className={`flex-row justify-between gap-3 py-3 ${props.isLast ? "" : "border-b border-night-border"}`}
    >
      <Text className="font-body text-sm text-on-night">{props.title}</Text>
      <Text className="flex-1 text-right font-body-bold text-sm text-surface">{props.value}</Text>
    </View>
  );
}
