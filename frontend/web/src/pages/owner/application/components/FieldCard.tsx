import { useTranslation } from "react-i18next";
import type { PartnerField } from "@/shared/api/types";
import { Field } from "@/shared/ui/field";
import { NumberField } from "@/shared/ui/number-field";
import { Select } from "@/shared/ui/select";
import { SmallButton } from "@/shared/ui/small-button";

const formats = ["5x5", "6x6", "7x7", "8x8", "11x11"] as const;
const surfaces = [
  "ArtificialGrass",
  "NaturalGrass",
  "Parquet",
  "Rubber",
] as const;

interface Props {
  field: PartnerField;
  onChange: (values: Partial<PartnerField>) => void;
  onRemove: () => void;
}

export function FieldCard({ field, onChange, onRemove }: Props) {
  const { t } = useTranslation();
  const price = field.pricePerHourMinor;

  return (
    <div className="grid items-end gap-4 rounded-xl border p-4 sm:grid-cols-2 md:grid-cols-4">
      <div className="sm:col-span-2">
        <Field
          label={t("owner.application.field.name")}
          value={field.name}
          onChange={(e) => onChange({ name: e.target.value })}
          maxLength={60}
          pattern=".*\S.*"
          required
        />
      </div>
      <Select
        label={t("owner.application.field.format")}
        value={field.format}
        onChange={(e) =>
          onChange({ format: e.target.value as PartnerField["format"] })
        }
      >
        {formats.map((format) => (
          <option key={format} value={format}>
            {format.replace("x", "×")}
          </option>
        ))}
      </Select>
      {/* Whole AZN, the API keeps qepik. */}
      <NumberField
        label={t("owner.application.field.price")}
        prefix="AZN"
        value={price === null ? null : price / 100}
        onChange={(azn) =>
          onChange({
            pricePerHourMinor: azn === null ? null : Math.round(azn * 100),
          })
        }
        min={1}
        max={1000}
        step={1}
        required
      />
      <div className="sm:col-span-2 md:col-span-2">
        <Select
          label={t("owner.application.field.surface")}
          value={field.surface}
          onChange={(e) =>
            onChange({ surface: e.target.value as PartnerField["surface"] })
          }
        >
          {surfaces.map((surface) => (
            <option key={surface} value={surface}>
              {t(`owner.application.surfaces.${surface}`)}
            </option>
          ))}
        </Select>
      </div>
      <NumberField
        label={t("owner.application.field.length")}
        value={field.lengthMeters}
        onChange={(lengthMeters) => onChange({ lengthMeters })}
        min={10}
        max={150}
        step={1}
      />
      <NumberField
        label={t("owner.application.field.width")}
        value={field.widthMeters}
        onChange={(widthMeters) => onChange({ widthMeters })}
        min={10}
        max={150}
        step={1}
      />
      <label className="flex h-11 items-center gap-2.5 text-sm font-medium">
        <input
          type="checkbox"
          checked={field.indoor}
          onChange={(e) => onChange({ indoor: e.target.checked })}
          className="size-5 accent-brand"
        />
        {t("owner.application.field.indoor")}
      </label>
      <div className="flex justify-end sm:col-start-2 md:col-start-4">
        <SmallButton variant="dangerOutline" onClick={onRemove}>
          {t("owner.application.delete")}
        </SmallButton>
      </div>
    </div>
  );
}
