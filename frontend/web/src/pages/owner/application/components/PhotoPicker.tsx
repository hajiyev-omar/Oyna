import { X } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useGetFieldRequestFileQuery } from "@/shared/api/fieldRequestsApi";
import {
  useDeletePhotoMutation,
  useUploadPhotoMutation,
} from "@/shared/api/partnerApi";
import type { FieldRequestFile, PartnerApplication } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { FilePicker } from "@/shared/ui/file-picker";

const maxPhotos = 10;

export function PhotoPicker({
  application,
}: {
  application: PartnerApplication;
}) {
  const { t } = useTranslation();
  const [upload, uploading] = useUploadPhotoMutation();
  const { id, photos } = application;

  return (
    <div className="flex flex-col gap-3.5">
      {photos.length > 0 && (
        <div className="grid grid-cols-2 gap-4 sm:grid-cols-4">
          {photos.map((photo) => (
            <Photo key={photo.id} applicationId={id} photo={photo} />
          ))}
        </div>
      )}
      {photos.length < maxPhotos && (
        <FilePicker
          title={t("owner.application.addPhoto")}
          text={t("owner.application.photosHint", { count: photos.length })}
          accept=".jpg,.jpeg,.png"
          isLoading={uploading.isLoading}
          error={uploading.error}
          onPick={upload}
        />
      )}
    </div>
  );
}

interface PhotoProps {
  applicationId: string;
  photo: FieldRequestFile;
}

function Photo({ applicationId, photo }: PhotoProps) {
  const { t } = useTranslation();
  const [remove, removing] = useDeletePhotoMutation();
  const { data: src } = useGetFieldRequestFileQuery({
    id: applicationId,
    fileId: photo.id,
  });

  return (
    <div>
      <div className="relative h-28 overflow-hidden rounded-[10px] bg-surface-muted">
        {src && (
          <img src={src} alt={photo.name} className="size-full object-cover" />
        )}
        <button
          type="button"
          aria-label={`${t("owner.application.delete")}: ${photo.name}`}
          disabled={removing.isLoading}
          onClick={() => remove(photo.id)}
          className="absolute top-0 right-0 flex size-11 items-center justify-center disabled:opacity-50"
        >
          <span className="rounded-full bg-ink p-1 text-on-ink">
            <X className="size-4" />
          </span>
        </button>
      </div>
      <ErrorText error={removing.error} />
    </div>
  );
}
