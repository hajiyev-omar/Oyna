import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetDisputeFileQuery } from "@/shared/api/disputesApi";
import type { DisputeFile } from "@/shared/api/types";
import { SmallButton } from "@/shared/ui/small-button";

interface Props {
  disputeId: string;
  file: DisputeFile;
}

export function DisputeFileView({ disputeId, file }: Props) {
  const { t } = useTranslation();
  const isVideo = file.contentType.startsWith("video/");

  // A video is big, so it is loaded only after a click.
  const [isOpen, setIsOpen] = useState(!isVideo);
  const { data: src, currentData, isError } = useGetDisputeFileQuery(
    { id: disputeId, fileId: file.id },
    { skip: !isOpen },
  );

  if (!isOpen)
    return (
      <div>
        <SmallButton variant="outline" onClick={() => setIsOpen(true)}>
          {t("admin.disputes.showVideo")}
        </SmallButton>
      </div>
    );
  if (isError && !currentData)
    return (
      <p className="text-sm text-danger">{t("errors.Client.Unknown")}</p>
    );
  if (!src)
    return (
      <p className="text-sm text-text-secondary">{t("common.loading")}</p>
    );
  if (isVideo) return <video src={src} controls className="rounded-xl" />;
  return (
    <a href={src} target="_blank" rel="noreferrer">
      <img src={src} alt="" className="max-h-60 rounded-xl" />
    </a>
  );
}
