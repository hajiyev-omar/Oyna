import { useTranslation } from "react-i18next";
import type { FieldRequest } from "@/shared/api/types";
import { formatDateTime } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { SmallButton } from "@/shared/ui/small-button";
import { StatusBadge } from "./StatusBadge";

interface Props {
  request: FieldRequest;
  isFirst: boolean;
}

export function RequestRow({ request, isFirst }: Props) {
  const { t } = useTranslation();
  const total = request.documents.length;
  const uploaded = request.documents.filter((d) => d.fileName).length;

  return (
    <tr>
      <td>{request.id}</td>
      <td>{request.company}</td>
      <td>
        {request.complex} ·{" "}
        {t("admin.fieldRequests.fieldsCount", { count: request.fieldsCount })}
      </td>
      <td>{request.district}</td>
      <td>{formatDateTime(request.sentAt)}</td>
      <td>
        <Badge tone={uploaded === total ? "success" : "warning"}>
          {uploaded} / {total}
        </Badge>
      </td>
      <td className="space-x-3 text-right">
        {request.status !== "Pending" && (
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
