import { cn } from "@/shared/lib/utils";

interface Props {
  labels: string[];
  active: number;
  onChange: (index: number) => void;
}

export function Tabs({ labels, active, onChange }: Props) {
  return (
    <div className="flex max-w-120 gap-1 rounded-xl bg-surface-muted p-1">
      {labels.map((label, index) => (
        <button
          key={label}
          type="button"
          aria-pressed={index === active}
          onClick={() => onChange(index)}
          className={cn(
            "h-9 flex-1 rounded-[10px] text-sm font-medium text-text-secondary pointer-coarse:h-11",
            index === active && "bg-surface font-semibold text-foreground",
          )}
        >
          {label}
        </button>
      ))}
    </div>
  );
}
