import { Pressable, Text, View } from "react-native";

interface Props {
  title: string;
  text: string;
  selected: boolean;
  onPress: () => void;
}

export function RadioCard({ title, text, selected, onPress }: Props) {
  return (
    <Pressable
      accessibilityRole="radio"
      accessibilityState={{ checked: selected }}
      onPress={onPress}
      className={`min-h-[50px] flex-row items-center gap-3 rounded-2xl border-2 bg-surface px-3.5 py-2 ${selected ? "border-brand" : "border-border"}`}
    >
      <View
        className={`h-5 w-5 items-center justify-center rounded-full border-2 ${selected ? "border-brand" : "border-input-strong"}`}
      >
        {selected && <View className="h-2.5 w-2.5 rounded-full bg-brand" />}
      </View>
      <View className="flex-1">
        <Text className="font-body-bold text-base text-ink">{title}</Text>
        <Text className="font-body text-xs text-text-secondary">{text}</Text>
      </View>
    </Pressable>
  );
}
