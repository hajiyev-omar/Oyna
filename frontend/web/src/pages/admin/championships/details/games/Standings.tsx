import { useTranslation } from "react-i18next";
import { useGetStandingsQuery } from "@/shared/api/gamesApi";
import type { Championship } from "@/shared/api/types";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Table } from "@/shared/ui/table";

const columns = [
  "place",
  "team",
  "played",
  "wins",
  "draws",
  "losses",
  "goals",
  "points",
] as const;

export function Standings({ championship }: { championship: Championship }) {
  const { t } = useTranslation();
  const { data, isError, refetch } = useGetStandingsQuery(championship.id);

  if (!data)
    return isError ? (
      <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
    ) : (
      <Loading />
    );

  return data.map((group) => (
    <section key={group.name} className="flex flex-col gap-2">
      <h2 className="text-lg font-semibold">
        {championship.form.system === "League"
          ? t("admin.championships.table")
          : t("admin.championships.group", { name: group.name })}
      </h2>
      <Table
        columns={columns.map((c) => t(`admin.championships.standings.${c}`))}
      >
        {group.rows.map((row) => (
          <tr key={row.team.id}>
            <td>{row.place}</td>
            <td className="font-semibold">{row.team.name}</td>
            <td>{row.played}</td>
            <td>{row.wins}</td>
            <td>{row.draws}</td>
            <td>{row.losses}</td>
            <td>
              {row.goalsFor} : {row.goalsAgainst}
            </td>
            <td className="font-semibold">{row.points}</td>
          </tr>
        ))}
      </Table>
    </section>
  ));
}
