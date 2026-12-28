import { useTranslation } from "react-i18next";
import { useGetPlayerPhotoQuery } from "@/shared/api/disputesApi";

// The photo from the profile, to compare with the files of the dispute.
export function PlayerPhoto({ playerId }: { playerId: string }) {
  const { t } = useTranslation();
  const { data: src, currentData, isError } = useGetPlayerPhotoQuery(playerId);

  if (isError && !currentData)
    return (
      <p className="text-sm text-text-secondary">
        {t("admin.disputes.noPhoto")}
      </p>
    );
  if (!src) return null;
  return (
    <img
      src={src}
      alt={t("admin.disputes.profilePhoto")}
      className="size-24 rounded-xl object-cover"
    />
  );
}
