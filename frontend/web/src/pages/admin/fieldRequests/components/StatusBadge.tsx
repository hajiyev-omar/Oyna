import { useTranslation } from "react-i18next";
import type { FieldRequest } from "@/shared/api/types";
import { Badge } from "@/shared/ui/badge";

const tones = {
  Pending: "warning",
  Approved: "success",
  Rejected: "danger",
} as const;

export function StatusBadge({ status }: { status: FieldRequest["status"] }) {
  const { t } = useTranslation();
  return (
    <Badge tone={tones[status]}>
      {t(`admin.fieldRequests.status.${status}`)}
    </Badge>
  );
}
