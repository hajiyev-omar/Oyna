import type { ComponentProps } from "react";

export function Button({ type = "button", ...props }: ComponentProps<"button">) {
  return (
    <button
      type={type}
      className="h-13 rounded-2xl bg-ink px-4 text-base font-semibold text-lime hover:bg-ink/80 focus-visible:ring-3 focus-visible:ring-ring/50 disabled:opacity-50"
      {...props}
    />
  );
}
