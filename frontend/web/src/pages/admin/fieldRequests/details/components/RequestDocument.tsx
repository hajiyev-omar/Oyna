import { useTranslation } from "react-i18next";
import { useGetFieldRequestFileQuery } from "@/shared/api/fieldRequestsApi";
import type { FieldRequestFile } from "@/shared/api/types";
import { FileRow } from "@/shared/ui/file-row";

interface Props {
  requestId: string;
  file: FieldRequestFile;
}

export function RequestDocument({ requestId, file }: Props) {
  const { t } = useTranslation();
  const { data: href } = useGetFieldRequestFileQuery({
    id: requestId,
    fileId: file.id,
  });

  return (
    <FileRow
      title={t(`admin.fieldRequests.document.${file.kind}`)}
      fileName={file.name}
    >
      {href && (
        <a
          href={href}
          target="_blank"
          rel="noreferrer"
          className="text-sm font-semibold text-brand-pressed"
        >
          {t("admin.fieldRequests.open")}
        </a>
      )}
    </FileRow>
  );
}
