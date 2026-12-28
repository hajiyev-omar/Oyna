import { Pressable, Text } from "react-native";

interface Props {
  title: string;
  selected: boolean;
  onPress: () => void;
}

export function Chip({ title, selected, onPress }: Props) {
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityState={{ selected }}
      hitSlop={4}
      onPress={onPress}
      className={`h-9 justify-center rounded-full border px-3.5 ${selected ? "border-ink bg-ink" : "border-border bg-surface"}`}
    >
      <Text className={`font-body text-sm ${selected ? "text-surface" : "text-ink"}`}>{title}</Text>
    </Pressable>
  );
}
