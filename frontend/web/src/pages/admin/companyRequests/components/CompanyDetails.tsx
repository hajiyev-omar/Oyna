import { Check } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { StatusBadge } from "@/pages/admin/fieldRequests/components/StatusBadge";
import { RejectForm } from "@/pages/admin/fieldRequests/details/components/RejectForm";
import {
  useApproveCompanyRequestMutation,
  useGetCompanyRequestQuery,
  useRejectCompanyRequestMutation,
} from "@/shared/api/companyRequestsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { InfoItem } from "@/shared/ui/info-item";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Note } from "@/shared/ui/note";
import { SmallButton } from "@/shared/ui/small-button";
import { CompanyDocument } from "./CompanyDocument";

const reasons = ["Company", "Documents", "Domain", "Contact", "Other"] as const;

export function CompanyDetails({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data: request, currentData, isError, refetch } = useGetCompanyRequestQuery(id);
  const [approve, approval] = useApproveCompanyRequestMutation();
  const [reject, rejection] = useRejectCompanyRequestMutation();
  const [showReject, setShowReject] = useState(false);

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!request) return <Loading />;

  const { form, documents, decision, status } = request;
  const isLoading = approval.isLoading || rejection.isLoading;

  return (
    <div className="flex min-w-0 flex-col gap-4">
      <section className="flex flex-col gap-4 rounded-2xl border bg-surface px-4 py-5 sm:p-6">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <h2 className="text-lg leading-6 font-semibold">
            {form.companyName || `C-${request.number}`}
          </h2>
          {status === "Submitted" ? (
            <div className="flex gap-2">
              <SmallButton
                variant="dangerOutline"
                onClick={() => setShowReject(!showReject)}
              >
                {t("admin.fieldRequests.reject")}
              </SmallButton>
              <SmallButton
                variant="success"
                disabled={isLoading}
                onClick={() => approve(id)}
              >
                <Check className="size-4.5" />
                {t("admin.fieldRequests.approve")}
              </SmallButton>
            </div>
          ) : (
            <StatusBadge status={status} />
          )}
        </div>

        <ErrorText error={approval.error ?? rejection.error} />

        <div className="grid gap-4 wrap-anywhere sm:grid-cols-2">
          <InfoItem label={t("admin.fieldRequests.taxId")}>
            {form.voen ?? "—"}
          </InfoItem>
          <InfoItem label={t("admin.companyRequests.domain")}>
            {form.emailDomain ?? "—"}
          </InfoItem>
          <InfoItem label={t("admin.companyRequests.contact")}>
            {form.contactName ?? "—"}
          </InfoItem>
          <InfoItem label={t("admin.companyRequests.email")}>
            {form.contactEmail ?? "—"}
          </InfoItem>
          <InfoItem label={t("admin.companyRequests.phone")}>
            {form.contactPhone ?? "—"}
          </InfoItem>
        </div>

        {documents.map((file) => (
          <CompanyDocument key={file.id} requestId={id} file={file} />
        ))}

        {decision?.message && (
          <Note tone="warning">
            {t("admin.companyRequests.lastReject")}: {decision.message}
          </Note>
        )}
      </section>

      {status === "Submitted" && showReject && (
        <RejectForm
          reasons={reasons}
          messageLabel={t("admin.companyRequests.message")}
          disabled={isLoading}
          onReject={(reason, message) => reject({ id, reason, message })}
        />
      )}
    </div>
  );
}
