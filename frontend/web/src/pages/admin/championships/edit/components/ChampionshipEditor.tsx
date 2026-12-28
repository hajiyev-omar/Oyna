import { useRef, useState, type FormEvent } from "react";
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
import { getName } from "../../getName";
import { emptyForm, isFieldLocked, type FormProps } from "../form";
import { BusyWarning } from "./BusyWarning";
import { ComplexPicker } from "./ComplexPicker";
import { FormError } from "../../components/FormError";
import { MainFields } from "./MainFields";
import { MoneyFields } from "./MoneyFields";
import { RequirementFields } from "./RequirementFields";

const listUrl = "/admin/championships";

// Without a championship it creates a new draft.
export function ChampionshipEditor({
  championship,
}: {
  championship?: Championship;
}) {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const formRef = useRef<HTMLFormElement>(null);

  const [form, setForm] = useState(championship?.form ?? emptyForm);
  const [isChanged, setIsChanged] = useState(false);
  // The server refuses to save when another admin has a newer version.
  const [version, setVersion] = useState(championship?.version ?? 0);
  const [requestId] = useState(() => crypto.randomUUID());

  const [create, creating] = useCreateChampionshipMutation();
  const [save, saving] = useSaveChampionshipMutation();
  const [publish, publishing] = usePublishChampionshipMutation();
  const [remove, removing] = useDeleteChampionshipMutation();

  const status = championship?.status ?? "Draft";
  const isDraft = status === "Draft";
  const isOver = status === "Finished" || status === "Cancelled";
  const isLoading =
    creating.isLoading ||
    saving.isLoading ||
    publishing.isLoading ||
    removing.isLoading;
  const error =
    creating.error ?? saving.error ?? publishing.error ?? removing.error;

  function change(values: Partial<ChampionshipForm>) {
    setForm({ ...form, ...values });
    setIsChanged(true);
  }

  async function saveChanges(id: string) {
    publishing.reset();
    const { data } = await save({ ...form, id, version });
    if (!data) return;
    setVersion(data.version);
    setIsChanged(false);
    return data.version;
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (championship) {
      await saveChanges(championship.id);
      return;
    }
    const { data } = await create({ ...form, requestId });
    if (data) navigate(`${listUrl}/${data.id}/edit`, { replace: true });
  }

  async function handlePublish(id: string) {
    if (!formRef.current?.reportValidity()) return;
    const latest = isChanged ? await saveChanges(id) : version;
    if (!latest) return;
    const { data } = await publish({ id, version: latest });
    if (data) navigate(`${listUrl}/${id}`);
  }

  async function handleDelete(id: string) {
    if (!window.confirm(t("admin.championships.deleteQuestion"))) return;
    const { error } = await remove(id);
    if (!error) navigate(listUrl);
  }

  const fields: FormProps = {
    form,
    change,
    isLocked: (field) => isFieldLocked(status, field),
  };

  return (
    <form ref={formRef} onSubmit={handleSubmit} className="flex flex-col gap-6">
      <PageHeader
        backTo={isDraft ? listUrl : `${listUrl}/${championship?.id}`}
        title={
          championship
            ? (getName(championship.form.name, i18n.language) ??
              t("admin.championships.noName"))
            : t("admin.championships.new")
        }
        subtitle={
          isChanged
            ? t("admin.championships.notSaved")
            : t(`admin.championships.statuses.${status}`)
        }
      >
        {championship && isDraft && (
          <SmallButton
            variant="dangerOutline"
            disabled={isLoading}
            onClick={() => handleDelete(championship.id)}
          >
            {t("admin.championships.delete")}
          </SmallButton>
        )}
        {!isOver && (
          <SmallButton
            type="submit"
            variant={isDraft && championship ? "outline" : "primary"}
            disabled={isLoading || !isChanged}
          >
            {t(
              isDraft
                ? "admin.championships.saveDraft"
                : "admin.championships.save",
            )}
          </SmallButton>
        )}
        {championship && isDraft && (
          <SmallButton
            disabled={isLoading}
            onClick={() => handlePublish(championship.id)}
          >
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
          {championship && !isOver && <BusyWarning id={championship.id} />}
        </section>
        <div className="flex min-w-0 flex-col gap-4">
          <RequirementFields {...fields} />
          <MoneyFields {...fields} />
        </div>
      </div>
    </form>
  );
}
