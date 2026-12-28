import { useEffect, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import {
  useCreateChampionshipMutation,
  useDeleteChampionshipMutation,
  usePublishChampionshipMutation,
  useSaveChampionshipMutation,
} from "@/shared/api/championshipsApi";
import type { Championship, ChampionshipForm } from "@/shared/api/types";
import { Note } from "@/shared/ui/note";
import { PageHeader } from "@/shared/ui/page-header";
import { SmallButton } from "@/shared/ui/small-button";
import { FormError } from "../../components/FormError";
import { getName } from "../../getName";
import { emptyForm, isFieldLocked, type FormProps } from "../form";
import { BusyWarning } from "./BusyWarning";
import { ComplexPicker } from "./ComplexPicker";
import { MainFields } from "./MainFields";
import { MoneyFields } from "./MoneyFields";
import { RequirementFields } from "./RequirementFields";

const listUrl = "/admin/championships";
const autosaveDelay = 1000;

// Without a championship it creates a new draft.
export function ChampionshipEditor({
  championship,
}: {
  championship?: Championship;
}) {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const formRef = useRef<HTMLFormElement>(null);

  // The last answer of the server. Its version goes with the next save.
  const [saved, setSaved] = useState(championship);
  // What the admin sees. Answers of the server never replace it.
  const [form, setForm] = useState(championship?.form ?? emptyForm);
  const [savedForm, setSavedForm] = useState(form);
  const [failedForm, setFailedForm] = useState<ChampionshipForm>();
  const [requestId] = useState(() => crypto.randomUUID());

  const [create, creating] = useCreateChampionshipMutation();
  const [save, saving] = useSaveChampionshipMutation();
  const [publish, publishing] = usePublishChampionshipMutation();
  const [remove, removing] = useDeleteChampionshipMutation();

  const status = saved?.status ?? "Draft";
  const isDraft = status === "Draft";
  const isOver = status === "Finished" || status === "Cancelled";
  const isChanged = form !== savedForm;
  const isLoading =
    creating.isLoading ||
    saving.isLoading ||
    publishing.isLoading ||
    removing.isLoading;
  const error =
    creating.error ?? saving.error ?? publishing.error ?? removing.error;

  async function saveChanges() {
    publishing.reset();
    const { data } = saved
      ? await save({ ...form, id: saved.id, version: saved.version })
      : await create({ ...form, requestId });
    if (!data) {
      setFailedForm(form);
      return;
    }
    // A new draft gets its address without opening the page again: the admin may be typing.
    if (!saved)
      window.history.replaceState(
        window.history.state,
        "",
        `${listUrl}/${data.id}/edit`,
      );
    setSaved(data);
    setSavedForm(form);
    return data;
  }

  // Saves a draft a second after the last change, but never two times at once.
  // A form that was refused waits for the next change or for the button.
  const canAutosave =
    isDraft && isChanged && !isLoading && form !== failedForm;
  useEffect(() => {
    if (!canAutosave) return;
    const timer = setTimeout(() => {
      if (formRef.current?.checkValidity()) saveChanges();
    }, autosaveDelay);
    return () => clearTimeout(timer);
  });

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    saveChanges();
  }

  async function handlePublish() {
    if (!formRef.current?.reportValidity()) return;
    const latest = isChanged ? await saveChanges() : saved;
    if (!latest) return;
    const { id, version } = latest;
    const { data } = await publish({ id, version });
    if (data) navigate(`${listUrl}/${id}`);
  }

  async function handleDelete(id: string) {
    if (!window.confirm(t("admin.championships.deleteQuestion"))) return;
    const { error } = await remove(id);
    if (!error) navigate(listUrl);
  }

  function getSubtitle() {
    if (isChanged) return t("admin.championships.notSaved");
    if (isDraft) return t("admin.championships.autosave");
    return t(`admin.championships.statuses.${status}`);
  }

  const fields: FormProps = {
    form,
    change: (values) => setForm({ ...form, ...values }),
    isLocked: (field) => isFieldLocked(status, field),
  };

  return (
    <form ref={formRef} onSubmit={handleSubmit} className="flex flex-col gap-6">
      <PageHeader
        backTo={isDraft ? listUrl : `${listUrl}/${saved?.id}`}
        title={
          saved
            ? (getName(saved.form.name, i18n.language) ??
              t("admin.championships.noName"))
            : t("admin.championships.new")
        }
        subtitle={getSubtitle()}
      >
        {saved && isDraft && (
          <SmallButton
            variant="dangerOutline"
            disabled={isLoading}
            onClick={() => handleDelete(saved.id)}
          >
            {t("admin.championships.delete")}
          </SmallButton>
        )}
        {!isOver && (
          <SmallButton
            type="submit"
            variant={isDraft && saved ? "outline" : "primary"}
            disabled={isLoading || !isChanged}
          >
            {t(
              isDraft
                ? "admin.championships.saveDraft"
                : "admin.championships.save",
            )}
          </SmallButton>
        )}
        {saved && isDraft && (
          <SmallButton disabled={isLoading} onClick={handlePublish}>
            {t("admin.championships.publish")}
          </SmallButton>
        )}
      </PageHeader>

      <FormError error={error} />
      {!isOver && (
        <Note>
          {t(
            isDraft
              ? "admin.championships.draftNote"
              : "admin.championships.publishedNote",
          )}
        </Note>
      )}

      <div className="grid items-start gap-4 xl:grid-cols-[minmax(0,1.62fr)_minmax(0,1fr)]">
        <section className="flex min-w-0 flex-col gap-4 rounded-2xl border bg-surface px-4 py-5 sm:p-6">
          <MainFields {...fields} />
          <ComplexPicker {...fields} />
          {saved && !isOver && <BusyWarning id={saved.id} />}
        </section>
        <div className="flex min-w-0 flex-col gap-4">
          <RequirementFields {...fields} />
          <MoneyFields {...fields} />
        </div>
      </div>
    </form>
  );
}
