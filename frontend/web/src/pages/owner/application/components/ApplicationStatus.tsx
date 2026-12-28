import { Pencil } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useGetMyApplicationQuery } from "@/shared/api/partnerApi";
import type { PartnerApplication } from "@/shared/api/types";
import { useAuth } from "@/shared/auth/authSlice";
import { formatDateTime } from "@/shared/lib/format";
import { InfoItem } from "@/shared/ui/info-item";
import { SmallButton } from "@/shared/ui/small-button";
import { StatusCard } from "@/shared/ui/status-card";
import { ApplicationHeader } from "./ApplicationHeader";

interface Props {
  application: PartnerApplication;
  onEdit: () => void;
}

export function ApplicationStatus({ application, onEdit }: Props) {
  const { t } = useTranslation();
  const { user } = useAuth();
  // The decision, and then the role of an owner, appear here without a reload.
  useGetMyApplicationQuery(undefined, {
    pollingInterval: 15_000,
    refetchOnFocus: true,
  });

  const { status, form, decision, number, submittedAt } = application;
  if (status === "Draft") return null;

  const isOwner = user?.roles.includes("Owner");

  return (
    <div className="min-h-dvh">
      <ApplicationHeader />

      <main className="mx-auto flex max-w-256 flex-col gap-6 px-4 py-8">
        <StatusCard
          status={status}
          text={t(`owner.status.${status}.text`)}
          decision={decision}
        >
          <div className="grid gap-4 border-t pt-5 sm:grid-cols-3">
            <InfoItem label={t("owner.status.sentAt")}>
              {submittedAt && formatDateTime(submittedAt)}
            </InfoItem>
            <InfoItem label={t("owner.status.number")}>P-{number}</InfoItem>
            <InfoItem label={t("owner.status.company")}>
              {form.companyName} · VÖEN {form.voen}
            </InfoItem>
          </div>

          {status === "Rejected" && (
            <div>
              <SmallButton variant="outline" onClick={onEdit}>
                <Pencil className="size-4" />
                {t("owner.status.edit")}
              </SmallButton>
            </div>
          )}
          {status === "Approved" && (
            <div className="flex flex-wrap items-center gap-2.5">
              {isOwner ? (
                <SmallButton to="/owner/staff">
                  {t("owner.status.openPanel")}
                </SmallButton>
              ) : (
                <p className="text-sm text-text-secondary">
                  {t("owner.status.preparing")}
                </p>
              )}
              <SmallButton variant="outline" onClick={onEdit}>
                {t("owner.status.another")}
              </SmallButton>
            </div>
          )}
        </StatusCard>
      </main>
    </div>
  );
}
