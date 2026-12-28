import { Ban, EyeOff } from "lucide-react";
import { useTranslation } from "react-i18next";
import {
  useDecideForumReportMutation,
  useGetForumReportQuery,
} from "@/shared/api/forumApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatDate } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { InfoRow } from "@/shared/ui/info-row";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { SmallButton } from "@/shared/ui/small-button";
import { MessageCard } from "./MessageCard";
import { UndoForm } from "./UndoForm";

export function ReportDetails({ messageId }: { messageId: string }) {
  const { t } = useTranslation();
  const { data, currentData, isError, refetch } = useGetForumReportQuery(messageId);
  const [decide, { isLoading, error }] = useDecideForumReportMutation();

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  const { message, topic, reasons, complaints, authorPast } = data;
  const openCount = complaints.filter((item) => !item.decision).length;

  return (
    <section className="flex min-w-0 flex-col gap-3.5 rounded-2xl border bg-surface px-4 py-5 sm:p-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-lg leading-6 font-semibold wrap-anywhere">
          {t("admin.forum.topic")}: «{topic.title}»
        </h2>
        {openCount > 0 && (
          <Badge tone="danger">
            {t("admin.forum.complaintsCount", { count: openCount })}
          </Badge>
        )}
      </div>

      {/* A complaint can be about the first message, then there is only one. */}
      {topic.first.id !== message.id && <MessageCard message={topic.first} />}
      <MessageCard message={message} isReported />

      <div>
        {complaints.map((item, index) => (
          <InfoRow
            key={index}
            label={item.player?.name ?? t("admin.forum.deletedUser")}
            value={[t(`admin.forum.reasons.${item.reason}`), item.comment]
              .filter(Boolean)
              .join(": ")}
          />
        ))}
        {reasons.length > 1 && (
          <InfoRow
            label={t("admin.forum.reason")}
            value={reasons
              .map((r) => `${t(`admin.forum.reasons.${r.reason}`)} (${r.count})`)
              .join(", ")}
          />
        )}
        <InfoRow
          label={t("admin.forum.authorPast")}
          value={t("admin.forum.hiddenMessages", {
            count: authorPast.hiddenMessages,
          })}
        />
        {authorPast.writingBannedUntil && (
          <InfoRow
            label={t("admin.forum.bannedUntil")}
            value={formatDate(authorPast.writingBannedUntil)}
          />
        )}
      </div>

      <ErrorText error={error} />

      {openCount > 0 && (
        <div className="flex flex-wrap gap-2">
          <SmallButton
            variant="outline"
            disabled={isLoading}
            onClick={() => decide({ id: messageId, decision: "Reject" })}
          >
            {t("admin.forum.reject")}
          </SmallButton>
          <SmallButton
            variant="outline"
            disabled={isLoading}
            onClick={() => decide({ id: messageId, decision: "Hide" })}
          >
            <EyeOff className="size-4.5" />
            {t("admin.forum.hide")}
          </SmallButton>
          {message.author && (
            <SmallButton
              variant="danger"
              disabled={isLoading}
              onClick={() => decide({ id: messageId, decision: "HideAndBan" })}
            >
              <Ban className="size-4.5" />
              {t("admin.forum.hideAndBan")}
            </SmallButton>
          )}
        </div>
      )}

      {(message.isHidden || authorPast.writingBannedUntil) && (
        <UndoForm report={data} />
      )}
    </section>
  );
}
