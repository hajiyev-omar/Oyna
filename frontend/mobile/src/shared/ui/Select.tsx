import { useState } from "react";
import { Pressable, Text } from "react-native";
import { Icon } from "./Icon";
import { OptionList } from "./OptionList";

interface Props {
  label: string;
  placeholder: string;
  // An empty option is shown as the placeholder.
  options: string[];
  value: string;
  // When an option is an id and not a text.
  getLabel?: (option: string) => string;
  onChange: (value: string) => void;
}

export function Select({ label, placeholder, options, value, getLabel, onChange }: Props) {
  const text = value && getLabel ? getLabel(value) : value;
  const [isOpen, setIsOpen] = useState(false);

  return (
    <>
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={`${label}: ${text || placeholder}`}
        onPress={() => setIsOpen(true)}
        className="h-[52px] flex-row items-center justify-between rounded-xl border border-border bg-surface px-3.5"
      >
        <Text className={`font-body text-base ${value ? "text-ink" : "text-text-secondary"}`}>
          {text || placeholder}
        </Text>
        <Icon name="down" color="#4d5b54" />
      </Pressable>
      <OptionList
        isOpen={isOpen}
        options={options}
        value={value}
        getLabel={(option) => (option && getLabel ? getLabel(option) : option) || placeholder}
        onChange={onChange}
        onClose={() => setIsOpen(false)}
      />
    </>
  );
}
