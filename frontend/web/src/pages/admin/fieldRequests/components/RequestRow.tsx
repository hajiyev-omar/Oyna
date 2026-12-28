import { useTranslation } from "react-i18next";
import type { FieldRequestItem } from "@/shared/api/types";
import { formatDateTime } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { SmallButton } from "@/shared/ui/small-button";
import { StatusBadge } from "./StatusBadge";

const documentsNeeded = 3;

interface Props {
  request: FieldRequestItem;
  isFirst: boolean;
}

export function RequestRow({ request, isFirst }: Props) {
  const { t } = useTranslation();

  return (
    <tr>
      <td>P-{request.number}</td>
      <td>{request.companyName}</td>
      <td>
        {request.complexName} ·{" "}
        {t("admin.fieldRequests.fieldsCount", { count: request.fieldCount })}
      </td>
      <td>{request.district}</td>
      <td>{formatDateTime(request.submittedAt)}</td>
      <td>
        <Badge
          tone={
            request.documentCount === documentsNeeded ? "success" : "warning"
          }
        >
          {request.documentCount} / {documentsNeeded}
        </Badge>
      </td>
      <td className="space-x-3 text-right">
        {request.status !== "Submitted" && (
          <StatusBadge status={request.status} />
        )}
        <SmallButton
          to={`/admin/field-requests/${request.id}`}
          variant={isFirst ? "primary" : "outline"}
        >
          {t("admin.fieldRequests.open")}
        </SmallButton>
      </td>
    </tr>
  );
}
