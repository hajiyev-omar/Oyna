import { useState } from "react";
import { Modal, Pressable, ScrollView, Text } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { Icon } from "./Icon";

interface Props {
  label: string;
  placeholder: string;
  options: string[];
  value: string;
  onChange: (value: string) => void;
}

export function Select({ label, placeholder, options, value, onChange }: Props) {
  const [isOpen, setIsOpen] = useState(false);
  const { bottom } = useSafeAreaInsets();
  const close = () => setIsOpen(false);

  return (
    <>
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`${label}: ${value || placeholder}`}
        onPress={() => setIsOpen(true)}
        className="h-[52px] flex-row items-center justify-between rounded-xl border border-border bg-surface px-3.5"
      >
        <Text className={`font-body text-base ${value ? "text-ink" : "text-text-secondary"}`}>
          {value || placeholder}
        </Text>
        <Icon name="down" color="#4d5b54" />
      </Pressable>

      <Modal visible={isOpen} transparent animationType="slide" onRequestClose={close}>
        <Pressable accessible={false} onPress={close} className="flex-1 bg-ink/40" />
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
                close();
              }}
              className={`h-12 justify-center rounded-xl px-3.5 ${option === value ? "bg-brand-soft" : ""}`}
            >
              <Text className="font-body text-base text-ink">{option}</Text>
            </Pressable>
          ))}
        </ScrollView>
      </Modal>
    </>
  );
}
