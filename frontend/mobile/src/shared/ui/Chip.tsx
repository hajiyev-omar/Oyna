import { Pressable, Text } from "react-native";
import { Icon } from "./Icon";

interface Props {
  title: string;
  icon?: "calendar" | "filter" | "down";
  selected: boolean;
  onPress: () => void;
}

export function Chip({ title, icon, selected, onPress }: Props) {
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityState={{ selected }}
      hitSlop={4}
      onPress={onPress}
      className={`h-9 flex-row items-center gap-1.5 rounded-full border px-3.5 ${selected ? "border-ink bg-ink" : "border-border bg-surface"}`}
    >
      {icon && <Icon name={icon} size={18} color={selected ? "#fcfdfb" : "#0f2a1f"} />}
      <Text className={`font-body text-sm ${selected ? "text-surface" : "text-ink"}`}>{title}</Text>
    </Pressable>
  );
}
