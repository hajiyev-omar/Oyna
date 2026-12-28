import { useTranslation } from "react-i18next";
import { useGetCompanyRequestFileQuery } from "@/shared/api/companyRequestsApi";
import { FileRow } from "@/shared/ui/file-row";

interface Props {
  requestId: string;
  file: { id: string; name: string };
}

export function CompanyDocument({ requestId, file }: Props) {
  const { t } = useTranslation();
  const { data: href } = useGetCompanyRequestFileQuery({
    id: requestId,
    fileId: file.id,
  });

  return (
    <FileRow
      title={t("admin.fieldRequests.document.Registration")}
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
