import { CircleCheck, CircleX, Clock, Pencil } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useGetMyApplicationQuery } from "@/shared/api/partnerApi";
import type { PartnerApplication } from "@/shared/api/types";
import { useAuth } from "@/shared/auth/authSlice";
import { formatDateTime } from "@/shared/lib/format";
import { cn } from "@/shared/lib/utils";
import { InfoItem } from "@/shared/ui/info-item";
import { SmallButton } from "@/shared/ui/small-button";
import { ApplicationHeader } from "./ApplicationHeader";

const looks = {
  Submitted: { icon: Clock, color: "bg-warning-soft text-warning-foreground" },
  Approved: { icon: CircleCheck, color: "bg-brand-soft text-brand-pressed" },
  Rejected: { icon: CircleX, color: "bg-danger-bg text-danger-strong" },
};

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

  const { icon: Icon, color } = looks[status];
  const isOwner = user?.roles.includes("Owner");

  return (
    <div className="min-h-dvh">
      <ApplicationHeader />

      <main className="mx-auto flex max-w-256 flex-col gap-6 px-4 py-8">
        <h1 className="font-heading text-[26px] leading-8 font-semibold lg:text-[32px] lg:leading-10">
          {t("owner.status.title")}
        </h1>

        <section className="flex flex-col gap-5 rounded-2xl border bg-surface p-5 sm:p-7">
          <div className="flex items-center gap-4">
            <span
              className={cn(
                "flex size-14 shrink-0 items-center justify-center rounded-full",
                color,
              )}
            >
              <Icon className="size-7" />
            </span>
            <div className="min-w-0">
              <h2 className="text-[22px] leading-7 font-semibold">
                {t(`owner.status.${status}.title`)}
              </h2>
              <p className="text-[15px] text-text-secondary">
                {t(`owner.status.${status}.text`)}
              </p>
            </div>
          </div>

          {status === "Rejected" && decision && (
            <div className="rounded-xl bg-danger-bg px-4 py-3 text-sm">
              {decision.reason && (
                <p className="font-semibold">
                  {t(`admin.fieldRequests.reasons.${decision.reason}`)}
                </p>
              )}
              <p className="wrap-anywhere">{decision.message}</p>
            </div>
          )}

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
        </section>
      </main>
    </div>
  );
}
