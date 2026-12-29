import { Pressable, Text, View } from "react-native";

interface Props<T> {
  options: { value: T; title: string }[];
  value: T | null;
  onChange: (value: T) => void;
}

export function Segments<T>({ options, value, onChange }: Props<T>) {
  return (
    <View className="flex-row gap-1 rounded-[14px] bg-surface-muted p-1">
      {options.map((option) => {
        const isSelected = option.value === value;
        return (
          <Pressable
            key={option.title}
            accessibilityRole="button"
            accessibilityState={{ selected: isSelected }}
            hitSlop={{ top: 4, bottom: 4 }}
            onPress={() => onChange(option.value)}
            className={`h-10 flex-1 items-center justify-center rounded-[10px] ${isSelected ? "bg-surface" : ""}`}
          >
            <Text
              className={`text-center text-sm ${isSelected ? "font-body-bold text-ink" : "font-body text-text-secondary"}`}
            >
              {option.title}
            </Text>
          </Pressable>
        );
      })}
    </View>
  );
}
