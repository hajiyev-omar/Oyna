import { Check } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams } from "react-router";
import {
  useApproveFieldRequestMutation,
  useGetFieldRequestQuery,
  useRejectFieldRequestMutation,
} from "@/shared/api/fieldRequestsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatDateTime } from "@/shared/lib/format";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { SmallButton } from "@/shared/ui/small-button";
import { StatusBadge } from "../components/StatusBadge";
import { Checklist } from "./components/Checklist";
import { RejectForm } from "./components/RejectForm";
import { RequestInfo } from "./components/RequestInfo";

const reasons = [
  "Photos",
  "Documents",
  "Address",
  "Company",
  "Other",
] as const;

const listPath = "/admin/field-requests";

export default function FieldRequestPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { id = "" } = useParams();
  const { data: request, currentData, isError, refetch } = useGetFieldRequestQuery(id);
  const [approve, approval] = useApproveFieldRequestMutation();
  const [reject, rejection] = useRejectFieldRequestMutation();
  const [allChecked, setAllChecked] = useState(false);
  const [showReject, setShowReject] = useState(false);

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!request) return <Loading />;

  const isPending = request.status === "Submitted";
  const isLoading = approval.isLoading || rejection.isLoading;

  async function handleApprove() {
    const { error } = await approve(id);
    if (!error) navigate(listPath);
  }

  async function handleReject(reason: string, message: string) {
    const { error } = await reject({ id, reason, message });
    if (!error) navigate(listPath);
  }

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        backTo={listPath}
        title={request.form.companyName}
        subtitle={`${t("admin.fieldRequests.request")} P-${request.number} · ${formatDateTime(request.submittedAt)}`}
      >
        {isPending ? (
          <>
            <SmallButton
              variant="dangerOutline"
              onClick={() => setShowReject(!showReject)}
            >
              {t("admin.fieldRequests.reject")}
            </SmallButton>
            <SmallButton
              variant="success"
              disabled={!allChecked || isLoading}
              onClick={handleApprove}
            >
              <Check className="size-4.5" />
              {t("admin.fieldRequests.approve")}
            </SmallButton>
          </>
        ) : (
          <StatusBadge status={request.status} />
        )}
      </PageHeader>

      <ErrorText error={approval.error ?? rejection.error} />

      <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-[minmax(0,1.62fr)_minmax(0,1fr)]">
        <RequestInfo request={request} />

        {isPending && (
          <div className="flex min-w-0 flex-col gap-4">
            <Checklist onChange={setAllChecked} />
            {showReject && (
              <RejectForm
                reasons={reasons}
                messageLabel={t("admin.fieldRequests.message")}
                disabled={isLoading}
                onReject={handleReject}
              />
            )}
          </div>
        )}
      </div>
    </div>
  );
}
