import { ChevronDown } from "lucide-react";
import type { ComponentProps } from "react";

interface Props extends ComponentProps<"select"> {
  label: string;
}

export function Select({ label, ...props }: Props) {
  return (
    <label className="flex min-w-0 flex-col gap-1.5">
      <span className="text-sm leading-5 font-semibold">{label}</span>
      <span className="relative">
        <select
          className="h-11 w-full appearance-none rounded-xl border bg-surface pr-10 pl-3.5 text-base"
          {...props}
        />
        <ChevronDown className="pointer-events-none absolute top-3 right-3.5 size-5 text-text-secondary" />
      </span>
    </label>
  );
}
