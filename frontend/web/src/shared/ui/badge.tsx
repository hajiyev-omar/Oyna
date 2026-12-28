import type { ReactNode } from "react";
import { cn } from "@/shared/lib/utils";

const tones = {
  neutral: "bg-surface-muted text-text-secondary",
  success: "bg-brand-soft text-brand-pressed",
  warning: "bg-warning-soft text-warning-foreground",
  danger: "bg-danger-bg text-danger-strong",
};

export function Badge({ tone, children }: { tone: keyof typeof tones; children: ReactNode }) {
  return (
    <span
      className={cn(
        "inline-flex h-6.5 shrink-0 items-center rounded-lg px-2.5 text-xs font-semibold whitespace-nowrap",
        tones[tone],
      )}
    >
      {children}
    </span>
  );
}
