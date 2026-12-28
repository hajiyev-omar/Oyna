import { Info } from "lucide-react";
import type { ReactNode } from "react";
import { cn } from "@/shared/lib/utils";

const tones = {
  info: "bg-surface-muted text-text-secondary",
  success: "bg-brand-soft text-brand-pressed",
  warning: "bg-warning-soft text-warning-foreground",
  danger: "bg-danger-bg text-danger-strong",
};

interface Props {
  tone?: keyof typeof tones;
  children: ReactNode;
}

export function Note({ tone = "info", children }: Props) {
  return (
    <div
      className={cn(
        "flex items-center gap-2.5 rounded-xl px-3.5 py-3 text-sm",
        tones[tone],
      )}
    >
      <Info className="size-5 shrink-0" />
      <p>{children}</p>
    </div>
  );
}
