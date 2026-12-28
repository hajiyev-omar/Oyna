import { useTranslation } from "react-i18next";
import type { Championship, Game } from "@/shared/api/types";
import { GamesTable } from "./GamesTable";

const stages = [
  "RoundOf32",
  "RoundOf16",
  "QuarterFinal",
  "SemiFinal",
  "ThirdPlace",
  "Final",
] as const;

interface Props {
  championship: Championship;
  games: Game[];
}

export function PlayOff({ championship, games }: Props) {
  const { t } = useTranslation();

  return stages.map((stage) => {
    const stageGames = games.filter((game) => game.stage === stage);
    if (stageGames.length === 0) return null;

    return (
      <section key={stage} className="flex flex-col gap-2">
        <h2 className="text-lg font-semibold">
          {t(`admin.championships.stages.${stage}`)}
        </h2>
        <GamesTable championship={championship} games={stageGames} />
      </section>
    );
  });
}
