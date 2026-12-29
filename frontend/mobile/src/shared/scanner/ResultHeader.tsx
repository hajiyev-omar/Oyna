import { Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { Icon } from "@/shared/ui/Icon";

interface Props {
  isAllowed: boolean;
  title: string;
  subtitle: string;
}

// Green or red, to be understood from far away.
export function ResultHeader({ isAllowed, title, subtitle }: Props) {
  const { top } = useSafeAreaInsets();

  return (
    <View
      accessibilityLiveRegion="assertive"
      className={`flex-row items-center gap-3 px-5 pb-5 ${isAllowed ? "bg-brand" : "bg-[#b5473a]"}`}
      style={{ paddingTop: top + 10 }}
    >
      <View className="h-[52px] w-[52px] items-center justify-center rounded-full bg-white">
        <Icon
          name={isAllowed ? "check" : "close"}
          size={30}
          color={isAllowed ? "#187a41" : "#b5473a"}
        />
      </View>
      <View className="flex-1">
        <Text accessibilityRole="header" className="font-heading text-[32px] leading-10 text-white">
          {title}
        </Text>
        <Text className="font-body text-sm text-white">{subtitle}</Text>
      </View>
    </View>
  );
}
