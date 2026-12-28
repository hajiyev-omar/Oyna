import { useTranslation } from "react-i18next";
import type { DisputeDecision } from "@/shared/api/types";
import { Badge } from "@/shared/ui/badge";

export function DisputeStatus({
  decision,
}: {
  decision: DisputeDecision | null;
}) {
  const { t } = useTranslation();

  if (!decision)
    return <Badge tone="warning">{t("admin.disputes.waiting")}</Badge>;
  return (
    <Badge tone="success">{t(`admin.disputes.decisions.${decision}`)}</Badge>
  );
}
