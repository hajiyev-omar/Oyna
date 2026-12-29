import { Pressable, Text } from "react-native";
import { Icon, type IconName } from "./Icon";

const variants = {
  primary: { box: "h-[52px] bg-ink", text: "text-lime", color: "#b8e94a" },
  outline: {
    box: "h-[52px] border-[1.5px] border-ink bg-surface",
    text: "text-ink",
    color: "#0f2a1f",
  },
  lime: { box: "h-[52px] bg-lime", text: "text-ink", color: "#0f2a1f" },
  // On a dark background
  dark: { box: "h-[52px] border border-[#4b6a5b]", text: "text-surface", color: "#fcfdfb" },
  danger: { box: "h-[52px] bg-[#b5473a]", text: "text-white", color: "#ffffff" },
  text: { box: "h-11", text: "text-brand", color: "#187a41" },
};

interface Props {
  title: string;
  icon?: IconName;
  onPress: () => void;
  disabled?: boolean;
  variant?: keyof typeof variants;
}

export function Button({ title, icon, onPress, disabled, variant = "primary" }: Props) {
  const { box, text, color } = variants[variant];

  return (
    <Pressable
      accessibilityRole="button"
      disabled={disabled}
      onPress={onPress}
      className={`flex-row items-center justify-center gap-2 rounded-2xl px-4 active:opacity-80 disabled:opacity-50 ${box}`}
    >
      {icon && <Icon name={icon} color={color} />}
      <Text className={`text-center font-body-bold text-base ${text}`}>{title}</Text>
    </Pressable>
  );
}
