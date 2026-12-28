import { View } from "react-native";

const line = "border-2 border-surface/40";

// A drawing of a football field, shown when the field has no photo.
export function Pitch() {
  return (
    <View className="h-full items-center">
      <View className={`h-full w-[218px] flex-row items-center justify-between ${line}`}>
        <View className={`h-[42px] w-7 border-l-0 ${line}`} />
        <View className={`h-[42px] w-7 border-r-0 ${line}`} />
        <View className="absolute inset-0 items-center justify-center">
          <View className="absolute h-full w-0.5 bg-surface/40" />
          <View className={`h-[34px] w-[34px] rounded-full ${line}`} />
        </View>
      </View>
    </View>
  );
}
