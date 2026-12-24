import type { ComponentProps } from "react";

interface Props extends ComponentProps<"input"> {
  label: string;
  prefix?: string;
}

export function Field({ label, prefix, ...inputProps }: Props) {
  return (
    <label className="flex min-w-0 flex-col gap-1.5">
      <span className="text-sm leading-5 font-semibold">{label}</span>
      <div className="flex h-11 items-center gap-2.5 rounded-xl border bg-surface px-3.5 focus-within:border-brand focus-within:ring-1 focus-within:ring-brand">
        {prefix && <span className="border-r pr-2.5 text-base font-semibold">{prefix}</span>}
        <input
          {...inputProps}
          className="min-w-0 flex-1 bg-transparent text-base outline-none placeholder:text-text-secondary"
        />
      </div>
    </label>
  );
}
