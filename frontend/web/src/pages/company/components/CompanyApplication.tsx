import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetMyCompanyApplicationQuery } from "@/shared/api/companyApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { CompanyForm } from "./CompanyForm";
import { CompanyIntro } from "./CompanyIntro";
import { CompanyStatus } from "./CompanyStatus";

export function CompanyApplication() {
  const { t } = useTranslation();
  const { data, isError, refetch } = useGetMyCompanyApplicationQuery();
  const [isEditing, setIsEditing] = useState(false);

  if (data === undefined)
    return isError ? (
      <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
    ) : (
      <Loading />
    );

  const isDraft = !data || data.status === "Draft";
  const isCorrecting = isEditing && data?.status === "Rejected";

  if (isDraft || isCorrecting)
    return (
      <CompanyIntro>
        <CompanyForm
          application={data}
          onSubmitted={() => setIsEditing(false)}
        />
      </CompanyIntro>
    );
  return <CompanyStatus application={data} onEdit={() => setIsEditing(true)} />;
}
