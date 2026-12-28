import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import type { UserItem } from "@/shared/api/types";
import { formatRating } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { UserStatusBadge } from "./UserStatusBadge";

export function UserRow({ user }: { user: UserItem }) {
  const { t } = useTranslation();
  const name = user.player?.name;

  return (
    <tr>
      <td>
        <Link to={`/admin/users/${user.id}`} className="flex items-center gap-2.5">
          <span className="flex size-8 items-center justify-center rounded-full bg-surface-muted text-xs font-semibold">
            {name?.[0] ?? "?"}
          </span>
          <span className="flex flex-col">
            <span className="font-semibold">
              {name ?? t("admin.users.noProfile")}
            </span>
            <span className="text-xs text-text-secondary">
              ID {user.number}
            </span>
          </span>
        </Link>
      </td>
      <td>{user.phone}</td>
      <td>
        <Badge tone="neutral">
          {user.roles.map((role) => t(`admin.users.roles.${role}`)).join(" · ")}
        </Badge>
      </td>
      <td>{formatRating(user.player, t("admin.users.newPlayer"))}</td>
      <td>
        <UserStatusBadge status={user.status} until={user.blockedUntil} />
      </td>
    </tr>
  );
}
