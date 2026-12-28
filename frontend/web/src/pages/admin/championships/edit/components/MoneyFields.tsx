import { useTranslation } from "react-i18next";
import { Panel } from "@/shared/ui/panel";
import type { FormProps } from "../form";
import { MoneyField } from "../../components/NumberField";

const prizes = ["first", "second", "third"] as const;

export function MoneyFields({ form, change, isLocked }: FormProps) {
  const { t } = useTranslation();

  return (
    <Panel title={t("admin.championships.money")}>
      <div className="mt-2 flex flex-col gap-4">
        <MoneyField
          label={t("admin.championships.fields.entryFeeMinor")}
          prefix="AZN"
          disabled={isLocked("entryFeeMinor")}
          value={form.entryFeeMinor}
          onChange={(entryFeeMinor) => change({ entryFeeMinor })}
        />
        <div className="grid grid-cols-3 gap-3">
          {prizes.map((prize) => (
            <MoneyField
              key={prize}
              label={t(`admin.championships.prizes.${prize}`)}
              disabled={isLocked("prizesMinor")}
              value={form.prizesMinor[prize]}
              onChange={(value) =>
                change({ prizesMinor: { ...form.prizesMinor, [prize]: value } })
              }
            />
          ))}
        </div>
      </div>
    </Panel>
  );
}
