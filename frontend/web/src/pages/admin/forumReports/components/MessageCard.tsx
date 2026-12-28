import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import type { ForumMessage } from "@/shared/api/types";
import { formatDateTime, formatRating } from "@/shared/lib/format";
import { cn } from "@/shared/lib/utils";
import { Badge } from "@/shared/ui/badge";

interface Props {
  message: ForumMessage;
  isReported?: boolean;
}

export function MessageCard({ message, isReported }: Props) {
  const { t } = useTranslation();
  const { author, isOfficial } = message;

  return (
    <article
      className={cn(
        "flex flex-col gap-2 rounded-xl p-4 text-sm",
        isReported ? "border-2 border-danger" : "bg-surface-muted",
      )}
    >
      <div className="flex flex-wrap items-center gap-2 text-[13px] text-text-secondary">
        {author ? (
          <Link to={`/admin/users/${author.id}`} className="font-semibold">
            {author.name} ·{" "}
            {formatRating(author, t("admin.users.newPlayer"))}
          </Link>
        ) : (
          <span className="font-semibold">
            {isOfficial ? "Oyna" : t("admin.forum.deletedUser")}
          </span>
        )}
        <span>{formatDateTime(message.createdAt)}</span>
        {isReported && (
          <Badge tone="danger">{t("admin.forum.reported")}</Badge>
        )}
        {message.isHidden && (
          <Badge tone="neutral">{t("admin.fields.status.Hidden")}</Badge>
        )}
      </div>
      <p className="wrap-anywhere whitespace-pre-line">{message.text}</p>
    </article>
  );
}
