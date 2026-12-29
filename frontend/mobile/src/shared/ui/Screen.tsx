import type { ReactNode } from "react";
import { KeyboardAvoidingView, ScrollView, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";

interface Props {
  children: ReactNode;
  footer?: ReactNode;
  centered?: boolean;
}

// Scrollable content with a panel of buttons at the bottom, above the keyboard.
export function Screen({ children, footer, centered }: Props) {
  const { top, bottom } = useSafeAreaInsets();

  return (
    <KeyboardAvoidingView behavior="padding" className="flex-1 bg-background">
      <ScrollView
        keyboardShouldPersistTaps="handled"
        contentContainerStyle={{
          flexGrow: 1,
          justifyContent: centered ? "center" : undefined,
          paddingTop: top + 16,
          paddingHorizontal: 20,
          paddingBottom: footer ? 16 : bottom + 16,
        }}
      >
        {children}
      </ScrollView>
      {footer && (
        <View
          className="gap-2 border-t border-border bg-surface px-5 pt-3.5"
          style={{ paddingBottom: Math.max(bottom, 16) }}
        >
          {footer}
        </View>
      )}
    </KeyboardAvoidingView>
  );
}
