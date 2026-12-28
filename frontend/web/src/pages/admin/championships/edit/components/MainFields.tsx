import { useTranslation } from "react-i18next";
import type { ChampionshipFormat, ChampionshipSystem } from "@/shared/api/types";
import { Field } from "@/shared/ui/field";
import { Select } from "@/shared/ui/select";
import {
  formats,
  placesOf,
  suggestedSquad,
  systems,
  type FormProps,
} from "../form";
import { NumberField } from "../../components/NumberField";

const languages = ["az", "ru", "en"] as const;
const dates = ["startsOn", "endsOn", "registrationUntil"] as const;

export function MainFields({ form, change, isLocked }: FormProps) {
  const { t } = useTranslation();
  const label = (name: string) => t(`admin.championships.fields.${name}`);

  function changeFormat(value: string) {
    const format = (value || null) as ChampionshipFormat | null;
    change({ format, squadSize: format && suggestedSquad[format] });
  }

  // Every system has its own numbers of teams, so the number is chosen again.
  function changeSystem(value: string) {
    change({ system: (value || null) as ChampionshipSystem | null, places: null });
  }

  return (
    <>
      {languages.map((lang) => (
        <Field
          key={lang}
          label={label(`name.${lang}`)}
          minLength={3}
          maxLength={80}
          disabled={isLocked("name")}
          value={form.name[lang] ?? ""}
          onChange={(e) =>
            change({ name: { ...form.name, [lang]: e.target.value || null } })
          }
        />
      ))}

      <div className="grid gap-4 sm:grid-cols-2">
        <Select
          label={label("format")}
          disabled={isLocked("format")}
          value={form.format ?? ""}
          onChange={(e) => changeFormat(e.target.value)}
        >
          <option value="">—</option>
          {formats.map((format) => (
            <option key={format}>{format}</option>
          ))}
        </Select>

        <NumberField
          label={label("squadSize")}
          min={5}
          max={16}
          disabled={isLocked("squadSize")}
          value={form.squadSize}
          onChange={(squadSize) => change({ squadSize })}
        />

        <Select
          label={label("system")}
          disabled={isLocked("system")}
          value={form.system ?? ""}
          onChange={(e) => changeSystem(e.target.value)}
        >
          <option value="">—</option>
          {systems.map((system) => (
            <option key={system} value={system}>
              {t(`admin.championships.systems.${system}`)}
            </option>
          ))}
        </Select>

        <Select
          label={label("places")}
          disabled={isLocked("places") || !form.system}
          value={form.places ?? ""}
          onChange={(e) => change({ places: Number(e.target.value) || null })}
        >
          <option value="">—</option>
          {form.system &&
            placesOf[form.system].map((places) => (
              <option key={places}>{places}</option>
            ))}
        </Select>
      </div>

      <div className="grid gap-4 sm:grid-cols-3">
        {dates.map((date) => (
          <Field
            key={date}
            label={label(date)}
            type="date"
            min="2020-01-01"
            max="2100-12-31"
            disabled={isLocked(date)}
            value={form[date] ?? ""}
            onChange={(e) => change({ [date]: e.target.value || null })}
          />
        ))}
      </div>
    </>
  );
}
