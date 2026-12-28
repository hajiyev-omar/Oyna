import type { ReactNode } from "react";
import { cn } from "@/shared/lib/utils";

interface Props {
  isActive: boolean;
  onClick: () => void;
  children: ReactNode;
}

// A choice that can be on or off.
export function Chip({ isActive, onClick, children }: Props) {
  return (
    <button
      type="button"
      aria-pressed={isActive}
      onClick={onClick}
      className={cn(
        "h-9 rounded-full border px-3.5 text-sm font-medium disabled:opacity-60 pointer-coarse:h-11",
        isActive && "border-ink bg-ink text-on-ink",
      )}
    >
      {children}
    </button>
  );
}
