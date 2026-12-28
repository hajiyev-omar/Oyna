import { Trash2 } from "lucide-react";
import { useTranslation } from "react-i18next";
import {
  useDeleteDocumentMutation,
  useUploadDocumentMutation,
} from "@/shared/api/partnerApi";
import type { DocumentKind, FieldRequestFile } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatFileSize } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { FilePicker } from "@/shared/ui/file-picker";
import { FileRow } from "@/shared/ui/file-row";

interface Props {
  kind: DocumentKind;
  file?: FieldRequestFile;
}

export function DocumentRow({ kind, file }: Props) {
  const { t } = useTranslation();
  const [upload, uploading] = useUploadDocumentMutation();
  const [remove, removing] = useDeleteDocumentMutation();
  const title = t(`owner.application.fields.${kind}`);

  if (!file)
    return (
      <FilePicker
        title={title}
        text={t(
          kind === "DirectorId"
            ? "owner.application.bothSides"
            : "owner.application.fileTypes",
        )}
        accept=".pdf,.jpg,.jpeg,.png"
        isLoading={uploading.isLoading}
        error={uploading.error}
        onPick={(newFile) => upload({ kind, file: newFile })}
      />
    );

  return (
    <div>
      <FileRow
        title={title}
        fileName={`${file.name} · ${formatFileSize(file.sizeBytes)}`}
      >
        <Badge tone="success">{t("owner.application.uploaded")}</Badge>
        <button
          type="button"
          aria-label={`${t("owner.application.delete")}: ${title}`}
          disabled={removing.isLoading}
          onClick={() => remove(kind)}
          className="-my-2 -mr-3 flex size-11 shrink-0 items-center justify-center disabled:opacity-50"
        >
          <Trash2 className="size-4.5" />
        </button>
      </FileRow>
      <ErrorText error={removing.error} />
    </div>
  );
}
