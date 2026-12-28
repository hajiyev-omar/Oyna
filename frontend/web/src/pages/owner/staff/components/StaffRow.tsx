import { useTranslation } from "react-i18next";
import type { StaffMember } from "@/shared/api/types";
import { formatDateTime, formatNumber } from "@/shared/lib/format";
import { formatLocal } from "@/shared/lib/phone";
import { Badge } from "@/shared/ui/badge";

interface Props {
  member: StaffMember;
  disabled: boolean;
  onRemove: () => void;
}

export function StaffRow({ member, disabled, onRemove }: Props) {
  const { t } = useTranslation();
  const { name, phone, role, complexName, scansThisMonth, lastActiveAt } =
    member;

  return (
    <tr>
      <td>
        <div className="flex items-center gap-2.5">
          <span className="flex size-8 items-center justify-center rounded-full bg-surface-muted text-xs font-semibold">
            {name[0]}
          </span>
          <span className="flex flex-col">
            <span className="font-semibold">{name}</span>
            <span className="text-xs text-text-secondary">
              +994 {formatLocal(phone.slice(-9))}
            </span>
          </span>
        </div>
      </td>
      <td>{t(`owner.staff.roles.${role}`)}</td>
      <td>{complexName}</td>
      <td>{lastActiveAt ? formatNumber(scansThisMonth) : "—"}</td>
      <td>{lastActiveAt ? formatDateTime(lastActiveAt) : "—"}</td>
      <td>
        <Badge tone={lastActiveAt ? "success" : "warning"}>
          {t(lastActiveAt ? "owner.staff.active" : "owner.staff.waiting")}
        </Badge>
      </td>
      <td className="text-right">
        <button
          type="button"
          disabled={disabled}
          onClick={onRemove}
          className="-my-2 h-11 font-semibold text-danger-strong disabled:opacity-50"
        >
          {t("owner.staff.remove")}
        </button>
      </td>
    </tr>
  );
}
