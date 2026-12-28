import { useTranslation } from "react-i18next";
import type { SettingName } from "@/shared/api/types";
import { cn } from "@/shared/lib/utils";

interface Props {
  name: SettingName;
  min: number;
  max: number;
  value: number;
  isChanged: boolean;
  onChange: (value: number) => void;
}

export function SettingField({
  name,
  min,
  max,
  value,
  isChanged,
  onChange,
}: Props) {
  const { t } = useTranslation();

  return (
    <label className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2 border-b border-surface-muted py-2.5 last:border-b-0">
      <span className="min-w-0">
        <span className="block text-[15px] font-semibold">
          {t(`admin.settings.names.${name}`)}
        </span>
        <span className="text-[13px] text-text-secondary">
          {t(`admin.settings.hints.${name}`)} ({min}–{max})
        </span>
      </span>
      <span
        className={cn(
          "flex h-11 w-45 items-center gap-2.5 rounded-xl border px-3.5",
          isChanged && "border-brand bg-brand-soft",
        )}
      >
        <input
          type="number"
          required
          min={min}
          max={max}
          // An empty field is 0 inside and is shown as empty.
          value={value || (min === 0 ? value : "")}
          onChange={(e) => onChange(Number(e.target.value))}
          className="min-w-0 flex-1 bg-transparent text-right font-semibold outline-none"
        />
        <span className="text-sm text-text-secondary">
          {t(`admin.settings.units.${name}`)}
        </span>
      </span>
    </label>
  );
}
