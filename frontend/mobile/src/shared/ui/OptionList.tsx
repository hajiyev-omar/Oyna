import { Modal, Pressable, ScrollView, Text } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

interface Props {
  isOpen: boolean;
  options: string[];
  value: string;
  getLabel: (option: string) => string;
  onChange: (option: string) => void;
  onClose: () => void;
}

// A list of options that opens from the bottom of the screen.
export function OptionList({ isOpen, options, value, getLabel, onChange, onClose }: Props) {
  const { bottom } = useSafeAreaInsets();

  return (
    <Modal visible={isOpen} transparent animationType="slide" onRequestClose={onClose}>
      <Pressable accessible={false} onPress={onClose} className="flex-1 bg-ink/40" />
      <ScrollView
        className="max-h-[60%] bg-surface"
        contentContainerStyle={{ padding: 12, paddingBottom: bottom + 12 }}
      >
        {options.map((option) => (
          <Pressable
            key={option}
            accessibilityRole="button"
            onPress={() => {
              onChange(option);
              onClose();
            }}
            className={`h-12 justify-center rounded-xl px-3.5 ${option === value ? "bg-brand-soft" : ""}`}
          >
            <Text className="font-body text-base text-ink">{getLabel(option)}</Text>
          </Pressable>
        ))}
      </ScrollView>
    </Modal>
  );
}
