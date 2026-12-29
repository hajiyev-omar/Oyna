import type { ReactNode } from "react";
import { Text, View } from "react-native";
import { Icon } from "./Icon";

const tones = {
  neutral: { box: "bg-surface-muted", text: "text-text-secondary", color: "#4d5b54", icon: "info" },
  info: { box: "bg-brand-soft", text: "text-brand-pressed", color: "#12613a", icon: "info" },
  success: { box: "bg-brand-soft", text: "text-brand-pressed", color: "#12613a", icon: "check" },
  danger: { box: "bg-danger-soft", text: "text-danger", color: "#8e3329", icon: "info" },
  warning: { box: "bg-warning-soft", text: "text-warning-text", color: "#3a2a05", icon: "clock" },
} as const;

interface Props {
  tone: keyof typeof tones;
  children: ReactNode;
}

export function Note({ tone, children }: Props) {
  const { box, text, color, icon } = tones[tone];

  return (
    <View className={`flex-row items-center gap-2.5 rounded-xl px-3.5 py-3 ${box}`}>
      <Icon name={icon} size={20} color={color} />
      <Text className={`flex-1 font-body text-sm ${text}`}>{children}</Text>
    </View>
  );
}
