import { useTranslation } from "react-i18next";
import type { PartnerApplication } from "@/shared/api/types";
import { districts } from "@/shared/lib/districts";
import { Chip } from "@/shared/ui/chip";
import { Select } from "@/shared/ui/select";
import type { FormProps } from "../form";
import { FieldList } from "./FieldList";
import { HoursFields } from "./HoursFields";
import { LocationPicker } from "./LocationPicker";
import { PhotoPicker } from "./PhotoPicker";
import { TextField } from "./TextField";

const amenities = [
  "Shower",
  "Parking",
  "Lighting",
  "ChangingRoom",
  "Cafe",
  "Stands",
] as const;

interface Props extends FormProps {
  application: PartnerApplication | null;
}

export function ComplexStep({ application, ...props }: Props) {
  const { t } = useTranslation();
  const { form, change } = props;
  const chosen = form.amenities ?? [];

  function toggle(name: string) {
    change({
      amenities: chosen.includes(name)
        ? chosen.filter((other) => other !== name)
        : [...chosen, name],
    });
  }

  return (
    <div className="flex flex-col gap-6">
      <div className="grid gap-4 sm:grid-cols-2">
        <TextField {...props} name="complexName" maxLength={100} />
        <Select
          label={t("owner.application.fields.district")}
          value={form.district ?? ""}
          onChange={(e) => change({ district: e.target.value })}
        >
          <option value="">{t("owner.application.choose")}</option>
          {districts.map((name) => (
            <option key={name}>{name}</option>
          ))}
        </Select>
        <div className="sm:col-span-2">
          <TextField {...props} name="address" maxLength={300} />
        </div>
      </div>

      <Block
        title={t("owner.application.fields.latitude")}
        text={t("owner.application.mapHint")}
      >
        <LocationPicker
          latitude={form.latitude}
          longitude={form.longitude}
          onChange={change}
        />
      </Block>

      <HoursFields {...props} />

      <Block title={t("owner.application.fields.amenities")}>
        <div className="flex flex-wrap gap-2">
          {amenities.map((name) => (
            <Chip
              key={name}
              isActive={chosen.includes(name)}
              onClick={() => toggle(name)}
            >
              {t(`owner.application.amenities.${name}`)}
            </Chip>
          ))}
        </div>
      </Block>

      <Block
        title={t("owner.application.fields.fields")}
        text={t("owner.application.priceHint")}
      >
        <FieldList {...props} />
      </Block>

      <Block title={t("owner.application.fields.photos")}>
        {application && <PhotoPicker application={application} />}
      </Block>
    </div>
  );
}

function Block({
  title,
  text,
  children,
}: {
  title: string;
  text?: string;
  children: React.ReactNode;
}) {
  return (
    <section className="flex min-w-0 flex-col gap-2">
      <h3 className="text-sm font-semibold">{title}</h3>
      {text && <p className="text-[13px] text-text-secondary">{text}</p>}
      {children}
    </section>
  );
}
