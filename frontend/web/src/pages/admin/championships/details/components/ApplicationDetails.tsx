import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  useApproveApplicationMutation,
  useGetApplicationQuery,
  useRejectApplicationMutation,
} from "@/shared/api/championshipsApi";
import { formatDateTime, formatRating } from "@/shared/lib/format";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Note } from "@/shared/ui/note";
import { SmallButton } from "@/shared/ui/small-button";
import { Textarea } from "@/shared/ui/textarea";
import { FormError } from "../../components/FormError";

interface Props {
  championshipId: string;
  applicationId: string;
  canDecide: boolean;
}

export function ApplicationDetails({
  championshipId,
  applicationId,
  canDecide,
}: Props) {
  const { t } = useTranslation();
  const ids = { championshipId, applicationId };
  const { data, isError, refetch } = useGetApplicationQuery(ids);
  const [approve, approving] = useApproveApplicationMutation();
  const [reject, rejecting] = useRejectApplicationMutation();
  const [reason, setReason] = useState("");

  if (!data)
    return isError ? (
      <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
    ) : (
      <Loading />
    );

  const { status, squad, squadProblems } = data;
  const isLoading = approving.isLoading || rejecting.isLoading;
  const canApprove = canDecide && status === "Waiting";
  const canReject = canDecide && (status === "Waiting" || status === "Approved");
  // The server refuses a squad with somebody who has left the team.
  const someoneLeft = squadProblems.some((p) => p.problem === "LeftTeam");

  async function handleReject() {
    const { error } = await reject({ ...ids, reason: reason.trim() });
    if (!error) setReason("");
  }

  return (
    <div className="flex flex-col gap-4 py-2">
      <p className="text-text-secondary">
        {t("admin.championships.applications.appliedAt")}:{" "}
        {formatDateTime(data.appliedAt)}
      </p>

      {squadProblems.length > 0 && (
        <Note tone="danger">
          {squadProblems
            .map(
              (p) =>
                `${p.name}: ${t(`admin.championships.applications.squadProblems.${p.problem}`)}`,
            )
            .join(", ")}
        </Note>
      )}
      {data.rejectReason && (
        <Note tone="danger">
          {t("admin.championships.applications.rejectReason")}:{" "}
          {data.rejectReason}
        </Note>
      )}

      <ul className="grid gap-x-8 sm:grid-cols-2">
        {squad.map((player) => (
          <li
            key={player.id}
            className="flex justify-between gap-3 border-b border-surface-muted py-2"
          >
            <span>
              <Link to={`/admin/users/${player.id}`} className="font-semibold">
                {player.name}
              </Link>{" "}
              <span className="text-text-secondary">
                · {t(`admin.championships.positions.${player.position}`)}
              </span>
            </span>
            <span>{formatRating(player, t("admin.users.newPlayer"))}</span>
          </li>
        ))}
      </ul>

      {canReject && (
        <div className="flex max-w-120 flex-col gap-3">
          <Textarea
            label={t("admin.championships.applications.reason")}
            maxLength={500}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
          />
          <FormError error={approving.error ?? rejecting.error} />
          <div className="flex flex-wrap gap-2">
            {canApprove && (
              <SmallButton
                variant="success"
                disabled={isLoading || someoneLeft}
                onClick={() => approve(ids)}
              >
                {t("admin.championships.applications.approve")}
              </SmallButton>
            )}
            <SmallButton
              variant="dangerOutline"
              disabled={isLoading || reason.trim().length < 3}
              onClick={handleReject}
            >
              {t("admin.championships.applications.reject")}
            </SmallButton>
          </div>
        </div>
      )}
    </div>
  );
}
