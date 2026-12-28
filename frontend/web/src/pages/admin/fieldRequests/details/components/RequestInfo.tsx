import { useTranslation } from "react-i18next";
import type { FieldRequest } from "@/shared/api/types";
import { InfoItem } from "@/shared/ui/info-item";
import { Panel } from "@/shared/ui/panel";
import { RequestDocument } from "./RequestDocument";
import { RequestPhoto } from "./RequestPhoto";

export function RequestInfo({ request }: { request: FieldRequest }) {
  const { t } = useTranslation();
  const { form, documents, photos } = request;

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <Panel title={t("admin.fieldRequests.info")}>
        <div className="mt-2 grid gap-4 sm:grid-cols-2">
          <InfoItem label={t("admin.fieldRequests.taxId")}>
            {form.voen}
          </InfoItem>
          <InfoItem label={t("admin.fieldRequests.director")}>
            {form.directorName}
          </InfoItem>
          <InfoItem label={t("admin.fieldRequests.address")}>
            {form.address}, {form.district}
          </InfoItem>
        </div>
      </Panel>

      <Panel title={t("admin.fieldRequests.documents")}>
        <div className="mt-2 flex flex-col gap-2.5">
          {documents.map((file) => (
            <RequestDocument key={file.id} requestId={request.id} file={file} />
          ))}
        </div>
      </Panel>

      <Panel
        title={`${t("admin.fieldRequests.photos")} · ${photos.length}`}
      >
        <div className="mt-2 grid grid-cols-2 gap-4 sm:grid-cols-3">
          {photos.map((photo) => (
            <RequestPhoto
              key={photo.id}
              requestId={request.id}
              fileId={photo.id}
              name={photo.name}
            />
          ))}
        </div>
      </Panel>
    </div>
  );
}
