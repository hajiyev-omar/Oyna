import type { ComponentProps } from "react";

interface Props extends ComponentProps<"textarea"> {
  label: string;
}

export function Textarea({ label, ...props }: Props) {
  return (
    <label className="flex min-w-0 flex-col gap-1.5">
      <span className="text-sm leading-5 font-semibold">{label}</span>
      <textarea
        rows={3}
        className="rounded-xl border bg-surface px-3.5 py-3 text-base"
        {...props}
      />
    </label>
  );
}
