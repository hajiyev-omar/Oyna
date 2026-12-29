import { Text, View } from "react-native";

interface Props {
  title: string;
  value: string;
  isLast?: boolean;
}

export function InfoRow({ title, value, isLast }: Props) {
  return (
    <View
      className={`flex-row items-center justify-between gap-3 py-3 ${isLast ? "" : "border-b border-surface-muted"}`}
    >
      <Text className="font-body text-sm text-text-secondary">{title}</Text>
      <Text className="flex-1 text-right font-body-bold text-sm text-ink">{value}</Text>
    </View>
  );
}
