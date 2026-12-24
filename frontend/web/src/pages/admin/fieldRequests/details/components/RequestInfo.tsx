import { useTranslation } from "react-i18next";
import type { FieldRequest } from "@/shared/api/types";
import { Badge } from "@/shared/ui/badge";
import { FileRow } from "@/shared/ui/file-row";
import { InfoItem } from "@/shared/ui/info-item";
import { Panel } from "@/shared/ui/panel";
import { PitchPhoto } from "./PitchPhoto";

export function RequestInfo({ request }: { request: FieldRequest }) {
  const { t } = useTranslation();

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <Panel title={t("admin.fieldRequests.info")}>
        <div className="mt-2 grid gap-4 sm:grid-cols-2">
          <InfoItem label={t("admin.fieldRequests.taxId")}>
            {request.taxId} ·{" "}
            {request.taxIdFound ? (
              <span className="text-brand-pressed">
                {t("admin.fieldRequests.taxIdFound")}
              </span>
            ) : (
              <span className="text-danger-strong">
                {t("admin.fieldRequests.taxIdNotFound")}
              </span>
            )}
          </InfoItem>
          <InfoItem label={t("admin.fieldRequests.director")}>
            {request.director}
          </InfoItem>
          <InfoItem label={t("admin.fieldRequests.address")}>
            {request.address}, {request.district}
          </InfoItem>
        </div>
      </Panel>

      <Panel title={t("admin.fieldRequests.documents")}>
        <div className="mt-2 flex flex-col gap-2.5">
          {request.documents.map(({ type, fileName }) => (
            <FileRow
              key={type}
              title={t(`admin.fieldRequests.document.${type}`)}
              fileName={fileName ?? "—"}
            >
              <Badge tone={fileName ? "success" : "warning"}>
                {fileName
                  ? t("admin.fieldRequests.uploaded")
                  : t("admin.fieldRequests.missing")}
              </Badge>
            </FileRow>
          ))}
        </div>
      </Panel>

      <Panel
        title={`${t("admin.fieldRequests.photos")} · ${request.photosCount}`}
      >
        <div className="mt-2 grid grid-cols-2 gap-4 sm:grid-cols-3">
          {Array.from({ length: request.photosCount }, (_, index) => (
            <PitchPhoto key={index} />
          ))}
        </div>
      </Panel>
    </div>
  );
}
