import { useTranslation } from "react-i18next";

const rules = ["payment", "entry", "cancellation", "documents"] as const;

export function ContractStep() {
  const { t } = useTranslation();

  return (
    <div className="flex flex-col gap-4 text-sm">
      <ul className="flex list-disc flex-col gap-2 pl-5">
        {rules.map((rule) => (
          <li key={rule}>{t(`owner.application.contract.${rule}`)}</li>
        ))}
      </ul>
      <label className="flex min-h-11 cursor-pointer items-center gap-3 rounded-xl border px-4 py-3 font-semibold has-checked:border-brand">
        <input
          type="checkbox"
          required
          className="size-5 shrink-0 accent-brand"
        />
        {t("owner.application.contract.accept")}
      </label>
    </div>
  );
}
