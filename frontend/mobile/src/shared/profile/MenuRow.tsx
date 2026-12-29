import type { ReactNode } from "react";
import { Pressable, Text, View } from "react-native";
import { Icon, type IconName } from "@/shared/ui/Icon";

interface Props {
  icon: IconName;
  title: string;
  // On the right: "24", "+994 50 ••• 67"
  value?: string;
  // Something that waits for the player
  badge?: string;
  isDanger?: boolean;
  isLast?: boolean;
  disabled?: boolean;
  // Without it the row only shows the value.
  onPress?: () => void;
}

export function MenuRow({ icon, title, value, badge, isDanger, isLast, disabled, onPress }: Props) {
  return (
    <Pressable
      accessibilityRole={onPress ? "button" : undefined}
      disabled={!onPress || disabled}
      onPress={onPress}
      className={`min-h-[56px] flex-row items-center gap-3 py-2.5 active:opacity-80 ${isLast ? "" : "border-b border-surface-muted"}`}
    >
      <View className="h-9 w-9 items-center justify-center rounded-[10px] bg-surface-muted">
        <Icon name={icon} size={20} color={isDanger ? "#8e3329" : "#0f2a1f"} />
      </View>
      <Text className={`flex-1 font-body-bold text-base ${isDanger ? "text-danger" : "text-ink"}`}>
        {title}
      </Text>
      {badge && (
        <View className="h-[26px] justify-center rounded-lg bg-brand-soft px-2.5">
          <Text className="font-body-bold text-xs text-brand-pressed">{badge}</Text>
        </View>
      )}
      {value && <Text className="font-body text-sm text-text-secondary">{value}</Text>}
      {onPress && !isDanger && <Icon name="forward" size={20} color="#4d5b54" />}
    </Pressable>
  );
}

export const Menu = ({ children }: { children: ReactNode }) => (
  <View className="rounded-2xl border border-border bg-surface px-4 py-1">{children}</View>
);
