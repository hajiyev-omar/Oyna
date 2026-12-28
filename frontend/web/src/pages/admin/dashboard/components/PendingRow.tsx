import { ChevronRight, type LucideIcon } from "lucide-react";
import { Link } from "react-router";
import { Badge } from "@/shared/ui/badge";

interface Props {
  to: string;
  icon: LucideIcon;
  label: string;
  count?: number;
  danger?: boolean;
}

export function PendingRow({ to, icon: Icon, label, count, danger }: Props) {
  return (
    <Link to={to} className="flex items-center gap-3 border-b border-surface-muted py-3">
      <span className="flex size-9 shrink-0 items-center justify-center rounded-[10px] bg-surface-muted">
        <Icon className="size-4.5" />
      </span>
      <span className="min-w-0 flex-1 text-[15px] font-medium">{label}</span>
      <Badge tone={danger ? "danger" : "warning"}>{count ?? "—"}</Badge>
      <ChevronRight className="size-4.5 shrink-0 text-text-secondary" />
    </Link>
  );
}
