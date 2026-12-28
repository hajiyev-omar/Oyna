import { useTranslation } from "react-i18next";
import type { Championship } from "@/shared/api/types";
import { formatRating } from "@/shared/lib/format";
import { InfoRow } from "@/shared/ui/info-row";
import { Panel } from "@/shared/ui/panel";

export function GroupsPanel({ championship }: { championship: Championship }) {
  const { t } = useTranslation();
  const { draw, status, form } = championship;

  // A cancelled championship will never have groups.
  if (!draw && status === "Cancelled") return null;

  function getTitle(name: string | null) {
    // A play-off has no groups, only the order of the teams. A league is one group.
    if (!name) return t("admin.championships.teamOrder");
    if (form.system === "League") return t("admin.championships.systems.League");
    return t("admin.championships.group", { name });
  }

  return (
    <Panel title={t("admin.championships.groups")}>
      {draw ? (
        <div className="mt-3 grid items-start gap-2.5 md:grid-cols-2">
          {draw.groups.map((group) => (
            <section
              key={group.name}
              className="min-w-0 rounded-2xl border px-4 py-3.5"
            >
              <h3 className="text-[15px] font-semibold">
                {getTitle(group.name)}
              </h3>
              {group.teams.map((team) => (
                <InfoRow
                  key={team.id}
                  label={team.name}
                  value={formatRating(team, t("admin.users.newPlayer"))}
                />
              ))}
            </section>
          ))}
        </div>
      ) : (
        <p className="text-sm text-text-secondary">
          {t("admin.championships.noGroups")}
        </p>
      )}
    </Panel>
  );
}
