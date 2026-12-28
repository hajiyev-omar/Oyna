import type { ComponentProps } from "react";
import { useTranslation } from "react-i18next";
import { Field } from "@/shared/ui/field";
import type { FormProps } from "../form";

interface Props
  extends FormProps, Omit<ComponentProps<typeof Field>, "form" | "label"> {
  name: "companyName" | "voen" | "directorName" | "complexName" | "address";
}

export function TextField({ name, form, change, ...props }: Props) {
  const { t } = useTranslation();
  return (
    <Field
      {...props}
      label={t(`owner.application.fields.${name}`)}
      value={form[name] ?? ""}
      onChange={(e) => change({ [name]: e.target.value })}
    />
  );
}
