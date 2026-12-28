import { useTranslation } from "react-i18next";
import type { RequestStatus } from "@/shared/api/types";
import { Badge } from "@/shared/ui/badge";

const tones = {
  Submitted: "warning",
  Approved: "success",
  Rejected: "danger",
} as const;

export function StatusBadge({ status }: { status: RequestStatus }) {
  const { t } = useTranslation();
  return (
    <Badge tone={tones[status]}>
      {t(`admin.fieldRequests.status.${status}`)}
    </Badge>
  );
}
