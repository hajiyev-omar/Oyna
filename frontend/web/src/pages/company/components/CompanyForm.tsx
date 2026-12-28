import { useState, type ChangeEvent, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  useSaveMyCompanyApplicationMutation,
  useSubmitMyCompanyApplicationMutation,
  useUploadCompanyDocumentMutation,
} from "@/shared/api/companyApi";
import type {
  CompanyApplication,
  CompanyForm as FormValues,
} from "@/shared/api/types";
import { MissingError } from "@/shared/auth/MissingError";
import { formatFileSize } from "@/shared/lib/format";
import { formatLocal, toLocalDigits } from "@/shared/lib/phone";
import { Button } from "@/shared/ui/button";
import { Field } from "@/shared/ui/field";
import { FilePicker } from "@/shared/ui/file-picker";
import { Note } from "@/shared/ui/note";
import { Panel } from "@/shared/ui/panel";

const emptyForm: FormValues = {
  companyName: null,
  voen: null,
  emailDomain: null,
  contactName: null,
  contactPhone: null,
  contactEmail: null,
};

interface Props {
  application: CompanyApplication | null;
  onSubmitted: () => void;
}

export function CompanyForm({ application, onSubmitted }: Props) {
  const { t } = useTranslation();
  const [form, setForm] = useState(application?.form ?? emptyForm);
  // A chosen file is sent together with the form.
  const [file, setFile] = useState<File>();

  const [save, saving] = useSaveMyCompanyApplicationMutation();
  const [upload, uploading] = useUploadCompanyDocumentMutation();
  const [submit, submitting] = useSubmitMyCompanyApplicationMutation();
  const isLoading =
    saving.isLoading || uploading.isLoading || submitting.isLoading;

  const error = saving.error ?? submitting.error;
  const code = error && "status" in error ? error.data?.code : undefined;
  const isVoenTaken = code === "Companies.VoenTaken";
  const isDomainTaken = code === "Companies.DomainTaken";

  const document = application?.documents[0];
  const chosen = file
    ? { name: file.name, size: file.size }
    : document && { name: document.name, size: document.sizeBytes };

  function change(values: Partial<FormValues>) {
    setForm({ ...form, ...values });
    submitting.reset();
  }

  function getProps(name: keyof FormValues) {
    return {
      label: t(`company.fields.${name}`),
      value: form[name] ?? "",
      onChange: (e: ChangeEvent<HTMLInputElement>) =>
        change({ [name]: e.target.value }),
      required: true,
    };
  }

  // The file needs a saved application, and only a complete one can be sent.
  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    submitting.reset();

    const saved = await save(form);
    if (saved.error) return;

    if (file) {
      const uploaded = await upload(file);
      if (uploaded.error) return;
      setFile(undefined);
    }

    const submitted = await submit();
    if (!submitted.error) onSubmitted();
  }

  return (
    <Panel title={t("company.details")}>
      <form onSubmit={handleSubmit} className="mt-2 flex flex-col gap-4">
        {application?.status === "Rejected" && (
          <Note tone="danger">{application.decision?.message}</Note>
        )}

        <Field {...getProps("companyName")} maxLength={200} />
        <Field
          {...getProps("voen")}
          inputMode="numeric"
          maxLength={10}
          pattern="[0-9]{10}"
          title={t("owner.application.voenHint")}
          placeholder={t("owner.application.voenHint")}
          error={isVoenTaken ? t("company.voenTaken") : undefined}
        />
        <Field
          {...getProps("emailDomain")}
          prefix="@"
          onChange={(e) =>
            change({ emailDomain: e.target.value.replace(/^.*@/, "").trim() })
          }
          maxLength={253}
          pattern="[^.]+(\.[^.]+)+"
          title={t("company.domainFormat")}
          hint={t("company.domainHint")}
          error={isDomainTaken ? t("company.domainTaken") : undefined}
        />
        <FilePicker
          title={t("company.fields.Registration")}
          text={
            chosen
              ? `${chosen.name} · ${formatFileSize(chosen.size)}`
              : t("company.fileHint")
          }
          accept=".pdf"
          isLoading={uploading.isLoading}
          error={uploading.error}
          onPick={(newFile) => {
            uploading.reset();
            setFile(newFile);
          }}
        />
        <div className="grid gap-4 sm:grid-cols-2">
          <Field {...getProps("contactName")} maxLength={200} />
          <Field
            {...getProps("contactPhone")}
            prefix="+994"
            type="tel"
            placeholder="00 000 00 00"
            value={formatLocal(form.contactPhone?.slice(4) ?? "")}
            onChange={(e) => {
              const digits = toLocalDigits(e.target.value);
              change({ contactPhone: digits ? "+994" + digits : null });
            }}
            pattern="\d{2} \d{3} \d{2} \d{2}"
          />
        </div>
        <Field {...getProps("contactEmail")} type="email" maxLength={254} />

        {!isVoenTaken && !isDomainTaken && (
          <MissingError error={error} labels="company.fields" />
        )}
        <Button type="submit" disabled={isLoading}>
          {t("company.send")}
        </Button>
      </form>
    </Panel>
  );
}
