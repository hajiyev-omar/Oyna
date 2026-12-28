import { useTranslation } from "react-i18next";
import type { UserStatus } from "@/shared/api/types";
import { daysLeft } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";

const tones = {
  Active: "success",
  Warned: "warning",
  Blocked: "danger",
} as const;

interface Props {
  status: UserStatus;
  // The end of the block, null when there is no end
  until?: string | null;
}

export function UserStatusBadge({ status, until }: Props) {
  const { t } = useTranslation();

  return (
    <Badge tone={tones[status]}>
      {t(`admin.users.status.${status}`)}
      {until && ` · ${t("admin.fields.daysLeft", { count: daysLeft(until) })}`}
    </Badge>
  );
}
