import { skipToken } from "@reduxjs/toolkit/query";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useGetComplexesQuery } from "@/shared/api/complexesApi";
import {
  useGetFieldHoursQuery,
  useGetFieldsQuery,
} from "@/shared/api/fieldsApi";
import {
  useClearGameSlotMutation,
  usePlanGameMutation,
} from "@/shared/api/gamesApi";
import type { Championship, Game } from "@/shared/api/types";
import { todayInBaku } from "@/shared/lib/format";
import { Field } from "@/shared/ui/field";
import { Select } from "@/shared/ui/select";
import { SmallButton } from "@/shared/ui/small-button";
import { FormError } from "../../components/FormError";

interface Props {
  championship: Championship;
  game: Game;
  onDone: () => void;
}

// Complex → field → day → free hour. Every step needs the one before it.
export function SlotForm({ championship, game, onDone }: Props) {
  const { t } = useTranslation();
  const { startsOn, endsOn, format, complexIds } = championship.form;
  const today = todayInBaku();
  const firstDay = startsOn && startsOn > today ? startsOn : today;

  const [complexId, setComplexId] = useState("");
  const [fieldId, setFieldId] = useState("");
  const [date, setDate] = useState(firstDay);
  const [startsAt, setStartsAt] = useState("");

  const complexes = useGetComplexesQuery({});
  const fields = useGetFieldsQuery(
    complexId && format ? { complexId, format } : skipToken,
  );
  const hours = useGetFieldHoursQuery(
    fieldId && date ? { fieldId, date } : skipToken,
  );
  const [plan, planning] = usePlanGameMutation();
  const [clear, clearing] = useClearGameSlotMutation();

  const ids = { championshipId: championship.id, gameId: game.id };
  const isLoading = planning.isLoading || clearing.isLoading;
  const freeHours =
    hours.currentData?.hours.filter((hour) => hour.status === "Free") ?? [];

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const { error } = await plan({ ...ids, fieldId, startsAt });
    if (!error) onDone();
  }

  async function handleClear() {
    const { error } = await clear(ids);
    if (!error) onDone();
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-3 py-2">
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        <Select
          label={t("admin.championships.games.complex")}
          value={complexId}
          onChange={(e) => {
            setComplexId(e.target.value);
            setFieldId("");
            setStartsAt("");
          }}
        >
          <option value="">—</option>
          {complexes.data?.items
            .filter((complex) => complexIds.includes(complex.id))
            .map((complex) => (
              <option key={complex.id} value={complex.id}>
                {complex.name}
              </option>
            ))}
        </Select>

        <Select
          label={t("admin.championships.games.field")}
          disabled={!fields.currentData}
          value={fieldId}
          onChange={(e) => {
            setFieldId(e.target.value);
            setStartsAt("");
          }}
        >
          <option value="">—</option>
          {fields.currentData?.items.map((field) => (
            <option key={field.id} value={field.id}>
              {field.name}
            </option>
          ))}
        </Select>

        <Field
          label={t("admin.championships.games.day")}
          type="date"
          required
          min={firstDay}
          max={endsOn ?? undefined}
          value={date}
          onChange={(e) => {
            setDate(e.target.value);
            setStartsAt("");
          }}
        />

        <Select
          label={t("admin.championships.games.hour")}
          disabled={freeHours.length === 0}
          value={startsAt}
          onChange={(e) => setStartsAt(e.target.value)}
        >
          <option value="">—</option>
          {freeHours.map((hour) => (
            <option key={hour.startsAt} value={hour.startsAt}>
              {hour.time}
            </option>
          ))}
        </Select>
      </div>

      {fields.currentData?.items.length === 0 && (
        <p className="text-text-secondary">
          {t("admin.championships.noField")}
        </p>
      )}
      {hours.currentData && freeHours.length === 0 && (
        <p className="text-text-secondary">
          {t("admin.championships.games.noHours")}
        </p>
      )}

      <FormError
        error={
          planning.error ??
          clearing.error ??
          complexes.error ??
          fields.error ??
          hours.error
        }
      />

      <div className="flex flex-wrap gap-2">
        <SmallButton type="submit" disabled={isLoading || !startsAt}>
          {t("admin.championships.games.plan")}
        </SmallButton>
        {(game.slot || game.pendingSlot) && (
          <SmallButton
            variant="dangerOutline"
            disabled={isLoading}
            onClick={handleClear}
          >
            {t("admin.championships.games.clear")}
          </SmallButton>
        )}
      </div>
    </form>
  );
}
