import { TextInput, View } from "react-native";
import { Icon } from "./Icon";

interface Props {
  placeholder: string;
  value: string;
  onChange: (value: string) => void;
  maxLength?: number;
  autoFocus?: boolean;
}

export function SearchInput({ placeholder, value, onChange, maxLength = 100, autoFocus }: Props) {
  return (
    <View className="h-12 flex-row items-center gap-2.5 rounded-xl border border-border bg-surface px-3.5">
      <Icon name="search" size={20} color="#4d5b54" />
      <TextInput
        accessibilityLabel={placeholder}
        placeholder={placeholder}
        placeholderTextColor="#4d5b54"
        autoCorrect={false}
        autoFocus={autoFocus}
        returnKeyType="search"
        maxLength={maxLength}
        value={value}
        onChangeText={onChange}
        className="h-full flex-1 font-body text-[16px] text-ink"
      />
    </View>
  );
}
