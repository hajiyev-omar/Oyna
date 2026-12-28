import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useReopenRegistrationMutation } from "@/shared/api/championshipsApi";
import { todayInBaku } from "@/shared/lib/format";
import { Field } from "@/shared/ui/field";
import { SmallButton } from "@/shared/ui/small-button";
import { FormError } from "../../components/FormError";

export function ReopenForm({ id, onDone }: { id: string; onDone: () => void }) {
  const { t } = useTranslation();
  const [registrationUntil, setRegistrationUntil] = useState("");
  const [reopen, { isLoading, error }] = useReopenRegistrationMutation();

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const { error } = await reopen({ id, registrationUntil });
    if (!error) onDone();
  }

  return (
    <form
      onSubmit={handleSubmit}
      className="flex max-w-120 flex-col gap-3 rounded-2xl border bg-surface p-4"
    >
      <Field
        label={t("admin.championships.fields.registrationUntil")}
        type="date"
        required
        min={todayInBaku()}
        value={registrationUntil}
        onChange={(e) => setRegistrationUntil(e.target.value)}
      />
      <FormError error={error} />
      <div>
        <SmallButton type="submit" disabled={isLoading || !registrationUntil}>
          {t("admin.championships.reopen")}
        </SmallButton>
      </div>
    </form>
  );
}
