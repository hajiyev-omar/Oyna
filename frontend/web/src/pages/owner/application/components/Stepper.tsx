import { Check } from "lucide-react";
import { useTranslation } from "react-i18next";
import { cn } from "@/shared/lib/utils";
import { steps } from "../form";

interface Props {
  active: number;
  done: boolean[];
  disabled: boolean;
  onChange: (step: number) => void;
}

export function Stepper({ active, done, disabled, onChange }: Props) {
  const { t } = useTranslation();

  return (
    <ol className="grid grid-cols-2 gap-x-4 md:grid-cols-4">
      {steps.map((name, index) => {
        const isActive = index === active;
        const isDone = done[index] && !isActive;
        return (
          <li key={name}>
            <button
              type="button"
              aria-current={isActive ? "step" : undefined}
              disabled={disabled || isActive}
              onClick={() => onChange(index)}
              className={cn(
                "flex min-h-11 items-center gap-2.5 text-left text-sm font-medium text-text-secondary",
                (isActive || isDone) && "text-foreground",
                isActive && "font-semibold",
              )}
            >
              <span
                className={cn(
                  "flex size-7 shrink-0 items-center justify-center rounded-full border text-[13px] font-semibold",
                  isActive && "border-ink bg-ink text-lime",
                  isDone && "border-brand bg-brand text-white",
                )}
              >
                {isDone ? <Check className="size-4" /> : index + 1}
              </span>
              {t(`owner.application.steps.${name}`)}
            </button>
          </li>
        );
      })}
    </ol>
  );
}
