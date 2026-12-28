import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useCancelChampionshipMutation } from "@/shared/api/championshipsApi";
import { SmallButton } from "@/shared/ui/small-button";
import { Textarea } from "@/shared/ui/textarea";
import { FormError } from "../../components/FormError";

export function CancelForm({ id }: { id: string }) {
  const { t } = useTranslation();
  const [reason, setReason] = useState("");
  const [cancel, { isLoading, error }] = useCancelChampionshipMutation();

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    cancel({ id, reason: reason.trim() });
  }

  return (
    <form
      onSubmit={handleSubmit}
      className="flex max-w-120 flex-col gap-3 rounded-2xl border bg-surface p-4"
    >
      <Textarea
        label={t("admin.championships.reasonForPlayers")}
        maxLength={500}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      />
      <FormError error={error} />
      <div>
        <SmallButton
          type="submit"
          variant="danger"
          disabled={isLoading || reason.trim().length < 3}
        >
          {t("admin.championships.cancel")}
        </SmallButton>
      </div>
    </form>
  );
}
