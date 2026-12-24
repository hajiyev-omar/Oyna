import { Text, View } from "react-native";

export function Logo() {
  return (
    <View className="flex-row items-center gap-2.5">
      <View className="h-9 w-9 items-center justify-center rounded-[10px] bg-ink">
        <View className="h-[15px] w-[15px] rounded-full border-[3px] border-lime" />
      </View>
      <Text className="font-heading text-[27px] text-ink">Oyna</Text>
    </View>
  );
}
