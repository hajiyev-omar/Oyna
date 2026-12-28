import { useTranslation } from "react-i18next";
import { Panel } from "@/shared/ui/panel";
import type { FormProps } from "../form";
import { NumberField } from "../../components/NumberField";

export function RequirementFields({ form, change, isLocked }: FormProps) {
  const { t } = useTranslation();

  return (
    <Panel title={t("admin.championships.requirements")}>
      <div className="mt-2 flex flex-col gap-4">
        <label className="flex h-14 items-center justify-between gap-3 rounded-xl border px-4">
          {t("admin.championships.fields.corporateOnly")}
          <input
            type="checkbox"
            className="size-5 accent-brand"
            disabled={isLocked("corporateOnly")}
            checked={form.corporateOnly}
            onChange={(e) => change({ corporateOnly: e.target.checked })}
          />
        </label>
        <NumberField
          label={t("admin.championships.fields.minTeamRating")}
          min={1}
          max={5000}
          disabled={isLocked("minTeamRating")}
          value={form.minTeamRating}
          onChange={(minTeamRating) => change({ minTeamRating })}
        />
      </div>
    </Panel>
  );
}
