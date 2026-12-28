import { useTranslation } from "react-i18next";
import type { UserEvent } from "@/shared/api/types";
import { formatChange, formatDateTime } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { Table } from "@/shared/ui/table";

const columns = ["date", "event", "match", "result"] as const;

export function EventsTable({ events }: { events: UserEvent[] }) {
  const { t } = useTranslation();

  if (events.length === 0)
    return (
      <p className="rounded-2xl border bg-surface p-6 text-sm text-text-secondary">
        {t("admin.users.noEvents")}
      </p>
    );

  return (
    <Table columns={columns.map((c) => t(`admin.users.${c}`))}>
      {events.map((event) => (
        <tr key={event.kind + event.matchId + event.at}>
          <td>{formatDateTime(event.at)}</td>
          <td>{t(`admin.users.events.${event.kind}`)}</td>
          <td>{event.complexName}</td>
          <td>
            <EventResult event={event} />
          </td>
        </tr>
      ))}
    </Table>
  );
}

function EventResult({ event }: { event: UserEvent }) {
  const { t } = useTranslation();

  if (event.kind === "Complaint")
    return (
      <Badge tone={event.decision ? "neutral" : "warning"}>
        {t(`admin.users.decisions.${event.decision ?? "Open"}`)}
      </Badge>
    );

  if (event.ratingChange === null) return "—";

  return (
    <Badge tone={event.ratingChange < 0 ? "danger" : "success"}>
      {t("admin.users.ratingChange", {
        points: formatChange(event.ratingChange),
      })}
    </Badge>
  );
}
