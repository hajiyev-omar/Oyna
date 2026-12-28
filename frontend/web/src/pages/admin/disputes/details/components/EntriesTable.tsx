import { useTranslation } from "react-i18next";
import type { Dispute } from "@/shared/api/types";
import { formatDateTime } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { Table } from "@/shared/ui/table";

const columns = ["time", "player", "team", "scannedBy"] as const;

export function EntriesTable({ dispute }: { dispute: Dispute }) {
  const { t } = useTranslation();
  const { entries, enteredCount, seatCount } = dispute;

  return (
    <section className="flex flex-col gap-3">
      <div className="flex items-center justify-between gap-3">
        <h2 className="text-lg leading-6 font-semibold">
          {t("admin.disputes.entries")}
        </h2>
        <Badge tone="success">
          {t("admin.disputes.entered", {
            entered: enteredCount,
            seats: seatCount,
          })}
        </Badge>
      </div>

      <Table columns={columns.map((c) => t(`admin.disputes.${c}`))}>
        {entries.map((entry) => (
          <tr key={entry.player.id + entry.enteredAt}>
            <td>{formatDateTime(entry.enteredAt)}</td>
            <td>{entry.player.name}</td>
            <td>
              {entry.side ? t(`admin.disputes.sides.${entry.side}`) : "—"}
            </td>
            <td>
              {entry.staffName} ·{" "}
              {entry.method === "Qr"
                ? "QR"
                : t(`admin.disputes.manual.${entry.manualReason ?? "Other"}`)}
            </td>
          </tr>
        ))}
      </Table>
    </section>
  );
}
