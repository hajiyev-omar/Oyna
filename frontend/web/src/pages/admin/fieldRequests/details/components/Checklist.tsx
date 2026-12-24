import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Panel } from "@/shared/ui/panel";

const checks = ["company", "directorId", "address", "photos"] as const;

type Check = (typeof checks)[number];

export function Checklist({
  onChange,
}: {
  onChange: (allChecked: boolean) => void;
}) {
  const { t } = useTranslation();
  const [done, setDone] = useState<Check[]>([]);

  function toggle(check: Check) {
    const next = done.includes(check)
      ? done.filter((c) => c !== check)
      : [...done, check];
    setDone(next);
    onChange(next.length === checks.length);
  }

  return (
    <Panel title={t("admin.fieldRequests.checklist")}>
      {checks.map((check) => (
        <label
          key={check}
          className="flex cursor-pointer items-center gap-3 py-2 text-[15px] leading-5.5"
        >
          <input
            type="checkbox"
            checked={done.includes(check)}
            onChange={() => toggle(check)}
            className="size-5 shrink-0 accent-brand"
          />
          {t(`admin.fieldRequests.check.${check}`)}
        </label>
      ))}
    </Panel>
  );
}
