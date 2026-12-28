import { LayoutGrid } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  useCloseRegistrationMutation,
  useFormGroupsMutation,
} from "@/shared/api/championshipsApi";
import type { Championship } from "@/shared/api/types";
import { Note } from "@/shared/ui/note";
import { SmallButton } from "@/shared/ui/small-button";
import { FormError } from "../../components/FormError";
import { CancelForm } from "./CancelForm";
import { ReopenForm } from "./ReopenForm";

// Shows only what the status of the championship allows.
export function StatusActions({ championship }: { championship: Championship }) {
  const { t } = useTranslation();
  const [openForm, setOpenForm] = useState<"reopen" | "cancel">();
  const [close, closing] = useCloseRegistrationMutation();
  const [formGroups, forming] = useFormGroupsMutation();

  const { id, status, waiting, draw } = championship;
  if (status === "Finished" || status === "Cancelled") return null;

  const canFormGroups = status === "Closed" && !draw;
  const isLoading = closing.isLoading || forming.isLoading;

  function toggle(form: "reopen" | "cancel") {
    setOpenForm(openForm === form ? undefined : form);
  }

  function handleFormGroups() {
    // The groups are final.
    if (window.confirm(t("admin.championships.formGroupsQuestion")))
      formGroups(id);
  }

  return (
    <div className="flex flex-col gap-3">
      {canFormGroups && waiting > 0 && (
        <Note tone="warning">
          {t("admin.championships.decideFirst", { count: waiting })}
        </Note>
      )}

      <div className="flex flex-wrap gap-2">
        {canFormGroups && (
          <SmallButton
            disabled={isLoading || waiting > 0}
            onClick={handleFormGroups}
          >
            <LayoutGrid className="size-4.5" />
            {t("admin.championships.formGroups")}
          </SmallButton>
        )}
        {status === "Registration" && (
          <SmallButton
            variant="outline"
            disabled={isLoading}
            onClick={() => close(id)}
          >
            {t("admin.championships.closeRegistration")}
          </SmallButton>
        )}
        {canFormGroups && (
          <SmallButton variant="outline" onClick={() => toggle("reopen")}>
            {t("admin.championships.reopen")}
          </SmallButton>
        )}
        <SmallButton variant="dangerOutline" onClick={() => toggle("cancel")}>
          {t("admin.championships.cancel")}
        </SmallButton>
      </div>

      <FormError error={closing.error ?? forming.error} />

      {openForm === "reopen" && canFormGroups && (
        <ReopenForm id={id} onDone={() => setOpenForm(undefined)} />
      )}
      {openForm === "cancel" && <CancelForm id={id} />}
    </div>
  );
}
