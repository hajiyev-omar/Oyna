import { Plus } from "lucide-react";
import { useTranslation } from "react-i18next";
import type { PartnerField } from "@/shared/api/types";
import { SmallButton } from "@/shared/ui/small-button";
import { newField, type FormProps } from "../form";
import { FieldCard } from "./FieldCard";

const maxFields = 20;

export function FieldList({ form, change }: FormProps) {
  const { t } = useTranslation();
  const fields = form.fields ?? [];

  function changeField(index: number, values: Partial<PartnerField>) {
    change({
      fields: fields.map((field, i) =>
        i === index ? { ...field, ...values } : field,
      ),
    });
  }

  function add() {
    const name = t("owner.application.fieldName", {
      number: fields.length + 1,
    });
    change({ fields: [...fields, newField(name)] });
  }

  return (
    <div className="flex flex-col gap-4">
      {fields.map((field, index) => (
        <FieldCard
          key={index}
          field={field}
          onChange={(values) => changeField(index, values)}
          onRemove={() =>
            change({ fields: fields.filter((_, i) => i !== index) })
          }
        />
      ))}
      {fields.length < maxFields && (
        <div>
          <SmallButton variant="outline" onClick={add}>
            <Plus className="size-4" />
            {t("owner.application.addField")}
          </SmallButton>
        </div>
      )}
    </div>
  );
}
