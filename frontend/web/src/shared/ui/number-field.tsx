import type { ComponentProps } from "react";
import { Field } from "@/shared/ui/field";

interface Props
  extends Omit<ComponentProps<typeof Field>, "value" | "onChange" | "type"> {
  value: number | null;
  onChange: (value: number | null) => void;
}

// An empty input is null.
export function NumberField({ value, onChange, ...props }: Props) {
  return (
    <Field
      {...props}
      type="number"
      value={value ?? ""}
      onChange={(e) =>
        onChange(e.target.value === "" ? null : Number(e.target.value))
      }
    />
  );
}

// The API keeps money in qepik, the admin types AZN.
export function MoneyField({ value, onChange, ...props }: Props) {
  return (
    <NumberField
      {...props}
      min={0}
      max={100_000}
      step={0.01}
      value={value === null ? null : value / 100}
      onChange={(azn) => onChange(azn === null ? null : Math.round(azn * 100))}
    />
  );
}
