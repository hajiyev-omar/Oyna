import { Pencil } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useGetMyCompanyApplicationQuery } from "@/shared/api/companyApi";
import type { CompanyApplication } from "@/shared/api/types";
import { formatDateTime } from "@/shared/lib/format";
import { InfoItem } from "@/shared/ui/info-item";
import { SmallButton } from "@/shared/ui/small-button";
import { StatusCard } from "@/shared/ui/status-card";

interface Props {
  application: CompanyApplication;
  onEdit: () => void;
}

export function CompanyStatus({ application, onEdit }: Props) {
  const { t } = useTranslation();
  // The decision appears here without a reload.
  useGetMyCompanyApplicationQuery(undefined, {
    pollingInterval: 15_000,
    refetchOnFocus: true,
  });

  const { status, form, decision, number, submittedAt } = application;
  if (status === "Draft") return null;

  return (
    <div className="flex flex-col gap-6">
      <StatusCard
        status={status}
        text={t(`company.status.${status}`)}
        decision={decision}
      >
        <div className="grid gap-4 border-t pt-5 sm:grid-cols-2 lg:grid-cols-4">
          <InfoItem label={t("owner.status.company")}>
            {form.companyName}
          </InfoItem>
          <InfoItem label={t("company.domain")}>{form.emailDomain}</InfoItem>
          <InfoItem label={t("owner.status.sentAt")}>
            {submittedAt && formatDateTime(submittedAt)}
          </InfoItem>
          <InfoItem label={t("owner.status.number")}>C-{number}</InfoItem>
        </div>

        {status === "Rejected" && (
          <div>
            <SmallButton variant="outline" onClick={onEdit}>
              <Pencil className="size-4" />
              {t("owner.status.edit")}
            </SmallButton>
          </div>
        )}
      </StatusCard>
    </div>
  );
}
