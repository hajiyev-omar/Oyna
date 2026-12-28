import { ChevronLeft } from "lucide-react";
import {
  useCallback,
  useEffect,
  useRef,
  useState,
  type FormEvent,
} from "react";
import { useTranslation } from "react-i18next";
import {
  useSaveMyApplicationMutation,
  useSubmitMyApplicationMutation,
} from "@/shared/api/partnerApi";
import type { PartnerApplication, PartnerForm } from "@/shared/api/types";
import { MissingError } from "@/shared/auth/MissingError";
import { formatTime } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { Note } from "@/shared/ui/note";
import { Panel } from "@/shared/ui/panel";
import { SmallButton } from "@/shared/ui/small-button";
import { getForm, isStepDone, steps } from "../form";
import { ApplicationHeader } from "./ApplicationHeader";
import { CompanyStep } from "./CompanyStep";
import { ComplexStep } from "./ComplexStep";
import { ContractStep } from "./ContractStep";
import { DocumentsStep } from "./DocumentsStep";
import { Stepper } from "./Stepper";

const autosaveDelay = 1000;
const lastStep = steps.length - 1;

interface Props {
  // null: a new one, the first save creates it.
  application: PartnerApplication | null;
  onSubmitted: () => void;
}

export function ApplicationEditor({ application, onSubmitted }: Props) {
  const { t } = useTranslation();
  const formRef = useRef<HTMLFormElement>(null);
  const [step, setStep] = useState(0);

  // What the owner sees. Answers of the server never replace it.
  const [form, setForm] = useState(() => getForm(application));
  const [savedForm, setSavedForm] = useState(form);
  const [failedForm, setFailedForm] = useState<PartnerForm>();

  const [save, saving] = useSaveMyApplicationMutation();
  const [submit, submitting] = useSubmitMyApplicationMutation();

  const isChanged = form !== savedForm;
  const isLoading = saving.isLoading || submitting.isLoading;

  const change = useCallback((values: Partial<PartnerForm>) => {
    setForm((old) => ({ ...old, ...values }));
  }, []);

  async function saveChanges() {
    submitting.reset();
    const { error } = await save(form);
    if (error) setFailedForm(form);
    else setSavedForm(form);
    return !error;
  }

  // Saves a second after the last change, but never two times at once.
  // A form that was refused waits for the next change or for the button.
  const canAutosave = isChanged && !isLoading && form !== failedForm;
  useEffect(() => {
    if (!canAutosave) return;
    const timer = setTimeout(() => {
      if (formRef.current?.checkValidity()) saveChanges();
    }, autosaveDelay);
    return () => clearTimeout(timer);
  });

  async function openStep(next: number) {
    if (step !== lastStep && !formRef.current?.reportValidity()) return;
    // Files need a saved application.
    if ((isChanged || !application) && !(await saveChanges())) return;
    submitting.reset();
    setStep(next);
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (step < lastStep) {
      openStep(step + 1);
      return;
    }
    if (isChanged && !(await saveChanges())) return;
    const { error } = await submit();
    if (!error) onSubmitted();
  }

  function getSavedText() {
    if (isChanged) return t("owner.application.notSaved");
    if (!application) return "";
    return `${t("owner.application.saved")} · ${formatTime(application.savedAt)}`;
  }

  const fields = { form, change };

  return (
    <div className="min-h-dvh">
      <ApplicationHeader text={getSavedText()} />

      <main className="mx-auto flex max-w-236 flex-col gap-6 px-4 py-8">
        <div>
          <h1 className="font-heading text-[26px] leading-8 font-semibold lg:text-[32px] lg:leading-10">
            {t("owner.application.title")}
          </h1>
          <p className="text-text-secondary">
            {t("owner.application.subtitle")}
          </p>
        </div>

        {application?.status === "Rejected" && (
          <Note tone="danger">{application.decision?.message}</Note>
        )}

        <Stepper
          active={step}
          done={steps.map((_, index) => isStepDone(index, form, application))}
          disabled={isLoading}
          onChange={openStep}
        />

        <form
          ref={formRef}
          onSubmit={handleSubmit}
          className="flex flex-col gap-6"
        >
          <Panel
            title={`${step + 1}. ${t(`owner.application.steps.${steps[step]}`)}`}
            badge={
              <Badge tone="neutral">
                {t("owner.application.step")} {step + 1} / {steps.length}
              </Badge>
            }
          >
            <div className="mt-2">
              {step === 0 && <CompanyStep {...fields} />}
              {step === 1 && (
                <DocumentsStep documents={application?.documents ?? []} />
              )}
              {step === 2 && (
                <ComplexStep {...fields} application={application} />
              )}
              {step === 3 && <ContractStep />}
            </div>
          </Panel>

          <MissingError
            error={saving.error ?? submitting.error}
            labels="owner.application.fields"
          />

          <div className="flex justify-between gap-4">
            {step > 0 && (
              <SmallButton
                variant="outline"
                disabled={isLoading}
                onClick={() => openStep(step - 1)}
              >
                <ChevronLeft className="size-4" />
                {t("common.back")}
              </SmallButton>
            )}
            <div className="ml-auto">
              <SmallButton type="submit" disabled={isLoading}>
                {t(
                  step < lastStep
                    ? "owner.application.next"
                    : "owner.application.send",
                )}
              </SmallButton>
            </div>
          </div>
        </form>
      </main>
    </div>
  );
}
