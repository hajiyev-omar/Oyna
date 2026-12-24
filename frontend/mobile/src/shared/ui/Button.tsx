import { Pressable, Text } from "react-native";

interface Props {
  title: string;
  onPress: () => void;
  disabled?: boolean;
  variant?: "primary" | "text";
}

export function Button({ title, onPress, disabled, variant = "primary" }: Props) {
  const isPrimary = variant === "primary";

  return (
    <Pressable
      accessibilityRole="button"
      disabled={disabled}
      onPress={onPress}
      className={`items-center justify-center rounded-2xl px-4 active:opacity-80 disabled:opacity-50 ${isPrimary ? "h-[52px] bg-ink" : "h-11"}`}
    >
      <Text className={`font-body-bold text-base ${isPrimary ? "text-lime" : "text-brand"}`}>
        {title}
      </Text>
    </Pressable>
  );
}
