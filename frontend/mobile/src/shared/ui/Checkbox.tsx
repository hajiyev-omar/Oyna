import { View } from "react-native";
import { Icon } from "./Icon";

// Only the picture: the whole row is pressed.
export const Checkbox = ({ checked }: { checked: boolean }) => (
  <View
    className={`h-[22px] w-[22px] items-center justify-center rounded ${checked ? "bg-brand" : "border border-input-strong"}`}
  >
    {checked && <Icon name="check" size={18} color="#ffffff" />}
  </View>
);
