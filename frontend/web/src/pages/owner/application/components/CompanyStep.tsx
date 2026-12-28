import { useTranslation } from "react-i18next";
import type { FormProps } from "../form";
import { TextField } from "./TextField";

export function CompanyStep(props: FormProps) {
  const { t } = useTranslation();
  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <TextField {...props} name="companyName" maxLength={200} />
      <TextField
        {...props}
        name="voen"
        inputMode="numeric"
        maxLength={10}
        pattern="[0-9]{10}"
        placeholder={t("owner.application.voenHint")}
        title={t("owner.application.voenHint")}
      />
      <TextField {...props} name="directorName" maxLength={200} />
    </div>
  );
}
