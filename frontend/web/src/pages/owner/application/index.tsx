import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetMyApplicationQuery } from "@/shared/api/partnerApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { ApplicationEditor } from "./components/ApplicationEditor";
import { ApplicationStatus } from "./components/ApplicationStatus";

export default function OwnerApplicationPage() {
  const { t } = useTranslation();
  const { data, isError, refetch } = useGetMyApplicationQuery();
  // The owner corrects a rejected application or starts one for another complex.
  const [isEditing, setIsEditing] = useState(false);

  if (data === undefined)
    return isError ? (
      <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
    ) : (
      <Loading />
    );

  const isDraft = !data || data.status === "Draft";
  const canEdit = data?.status !== "Submitted";

  if (isDraft || (isEditing && canEdit))
    return (
      <ApplicationEditor
        // An approved application is over, so the next one starts empty.
        application={data?.status === "Approved" ? null : data}
        onSubmitted={() => setIsEditing(false)}
      />
    );
  return (
    <ApplicationStatus application={data} onEdit={() => setIsEditing(true)} />
  );
}
