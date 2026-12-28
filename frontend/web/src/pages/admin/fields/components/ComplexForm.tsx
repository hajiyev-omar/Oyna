import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  useHideComplexMutation,
  useShowComplexMutation,
} from "@/shared/api/complexesApi";
import type { Complex } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Field } from "@/shared/ui/field";
import { SmallButton } from "@/shared/ui/small-button";
import { Textarea } from "@/shared/ui/textarea";

interface Props {
  complex: Complex;
  onDone: () => void;
}

// The server needs a reason both to hide a complex and to show it again.
export function ComplexForm({ complex, onDone }: Props) {
  const { t } = useTranslation();
  const [reason, setReason] = useState("");
  const [days, setDays] = useState("");
  const [hide, hiding] = useHideComplexMutation();
  const [show, showing] = useShowComplexMutation();

  const { id } = complex;
  const isHidden = complex.status === "Hidden";
  const isLoading = hiding.isLoading || showing.isLoading;

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const form = { id, reason: reason.trim() };
    const { error } = isHidden
      ? await show(form)
      : await hide({ ...form, days: days ? Number(days) : null });
    if (!error) onDone();
  }

  return (
    <form onSubmit={handleSubmit} className="flex max-w-120 flex-col gap-3 py-2">
      {complex.hideReason && (
        <p className="whitespace-normal text-text-secondary">
          {t("admin.fields.hideReason")}: {complex.hideReason}
        </p>
      )}

      <Textarea
        label={t("admin.fields.reason")}
        maxLength={500}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      />

      {!isHidden && (
        <Field
          label={t("admin.fields.days")}
          placeholder={t("admin.fields.daysPlaceholder")}
          type="number"
          min={1}
          max={3650}
          value={days}
          onChange={(e) => setDays(e.target.value)}
        />
      )}

      <ErrorText error={hiding.error ?? showing.error} />

      <div>
        <SmallButton
          type="submit"
          variant={isHidden ? "success" : "danger"}
          disabled={isLoading || reason.trim().length < 3}
        >
          {t(isHidden ? "admin.fields.show" : "admin.fields.hide")}
        </SmallButton>
      </div>
    </form>
  );
}
