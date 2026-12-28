import { useTranslation } from "react-i18next";
import type { DisputeItem } from "@/shared/api/types";
import { formatDateTime } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { SmallButton } from "@/shared/ui/small-button";
import { DisputeStatus } from "./DisputeStatus";

export function DisputeRow({ dispute }: { dispute: DisputeItem }) {
  const { t } = useTranslation();
  const { kind, match, openedBy, decision } = dispute;

  const role = [
    openedBy.isCaptain && t("admin.disputes.captain"),
    openedBy.side && t(`admin.disputes.sides.${openedBy.side}`),
  ].filter(Boolean);

  return (
    <tr>
      <td>D-{dispute.number}</td>
      <td>
        <Badge tone={kind === "Person" ? "danger" : "neutral"}>
          {t(`admin.disputes.kinds.${kind}`)}
        </Badge>
      </td>
      <td>
        {match.complexName} · {formatDateTime(match.startsAt)}
      </td>
      <td>
        <span className="block font-semibold">{openedBy.name}</span>
        <span className="text-xs text-text-secondary">{role.join(" · ")}</span>
      </td>
      <td>{formatDateTime(dispute.openedAt)}</td>
      <td>
        <DisputeStatus decision={decision} />
      </td>
      <td className="text-right">
        <SmallButton
          to={`/admin/disputes/${dispute.id}`}
          variant={decision ? "outline" : "primary"}
        >
          {t(decision ? "admin.fieldRequests.open" : "admin.disputes.review")}
        </SmallButton>
      </td>
    </tr>
  );
}
