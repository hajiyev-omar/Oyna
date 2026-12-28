import { useTranslation } from "react-i18next";
import type { Championship, Game } from "@/shared/api/types";
import { Table } from "@/shared/ui/table";
import { GameRow } from "./GameRow";

const columns = ["number", "teams", "time", "result"] as const;

interface Props {
  championship: Championship;
  games: Game[];
}

export function GamesTable({ championship, games }: Props) {
  const { t } = useTranslation();

  return (
    <Table
      columns={[
        ...columns.map((c) => t(`admin.championships.games.${c}`)),
        "",
      ]}
    >
      {games.map((game) => (
        <GameRow key={game.id} championship={championship} game={game} />
      ))}
    </Table>
  );
}
