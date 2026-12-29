import { useState } from "react";
import { View, type GestureResponderEvent } from "react-native";

const THUMB = 24;

interface Props {
  label: string;
  min?: number;
  max: number;
  step: number;
  from: number;
  to: number;
  onChange: (from: number, to: number) => void;
}

// A line from min to max with two circles.
export function RangeSlider({ label, min = 0, max, step, from, to, onChange }: Props) {
  const [width, setWidth] = useState(0);
  const [active, setActive] = useState<"from" | "to">("from");

  const position = (value: number) => ((value - min) / (max - min)) * (width - THUMB);

  function valueAt(event: GestureResponderEvent) {
    const part = (event.nativeEvent.locationX - THUMB / 2) / (width - THUMB);
    return Math.round((min + part * (max - min)) / step) * step;
  }

  // The circles always stay at least one step apart.
  function move(thumb: "from" | "to", value: number) {
    if (thumb === "from") onChange(Math.max(min, Math.min(value, to - step)), to);
    else onChange(from, Math.min(max, Math.max(value, from + step)));
  }

  // The finger takes the nearest circle and keeps it until the end.
  function start(event: GestureResponderEvent) {
    const value = valueAt(event);
    const thumb = Math.abs(value - from) < Math.abs(value - to) ? "from" : "to";
    setActive(thumb);
    move(thumb, value);
  }

  const thumb = (name: "from" | "to", value: number) => (
    <View
      accessible
      accessibilityRole="adjustable"
      accessibilityLabel={label}
      accessibilityValue={{ min, max, now: value }}
      accessibilityActions={[{ name: "increment" }, { name: "decrement" }]}
      onAccessibilityAction={({ nativeEvent }) =>
        move(name, value + (nativeEvent.actionName === "increment" ? step : -step))
      }
      className="absolute h-6 w-6 rounded-full border-2 border-brand bg-surface"
      style={{ left: position(value), pointerEvents: "none" }}
    />
  );

  return (
    <View
      onLayout={(event) => setWidth(event.nativeEvent.layout.width)}
      onStartShouldSetResponder={() => true}
      onResponderGrant={start}
      onResponderMove={(event) => move(active, valueAt(event))}
      onResponderTerminationRequest={() => false}
      className="h-11 justify-center"
    >
      <View className="h-1 rounded-full bg-surface-muted" style={{ pointerEvents: "none" }} />
      <View
        className="absolute h-1 bg-brand"
        style={{
          left: position(from) + THUMB / 2,
          width: Math.max(0, position(to) - position(from)),
          pointerEvents: "none",
        }}
      />
      {thumb("from", from)}
      {thumb("to", to)}
    </View>
  );
}
