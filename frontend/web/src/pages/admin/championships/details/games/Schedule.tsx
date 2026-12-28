import type { Championship, Game } from "@/shared/api/types";
import { GamesTable } from "./GamesTable";

interface Props {
  championship: Championship;
  games: Game[];
}

function getTime({ slot }: Game) {
  return slot ? new Date(slot.startsAt).getTime() : Infinity;
}

// All games by time, those without a time are the last.
export function Schedule({ championship, games }: Props) {
  const sorted = [...games].sort((a, b) => {
    const [timeA, timeB] = [getTime(a), getTime(b)];
    return timeA === timeB ? a.number - b.number : timeA - timeB;
  });

  return <GamesTable championship={championship} games={sorted} />;
}
