import { useTranslation } from "react-i18next";
import type { ChampionshipStatus as Status } from "@/shared/api/types";
import { Badge } from "@/shared/ui/badge";

const tones = {
  Draft: "neutral",
  Registration: "warning",
  Closed: "warning",
  Running: "success",
  Finished: "neutral",
  Cancelled: "danger",
} as const satisfies Record<Status, string>;

export function ChampionshipStatus({ status }: { status: Status }) {
  const { t } = useTranslation();
  return (
    <Badge tone={tones[status]}>
      {t(`admin.championships.statuses.${status}`)}
    </Badge>
  );
}
