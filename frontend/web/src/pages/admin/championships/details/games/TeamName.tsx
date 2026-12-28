import { useTranslation } from "react-i18next";
import { cn } from "@/shared/lib/utils";

interface Props {
  team: { name: string } | null;
  // "A1", "W13" or "L13"
  from: string | null;
  isWinner: boolean;
}

export function TeamName({ team, from, isWinner }: Props) {
  const { t } = useTranslation();

  function getSource(code: string) {
    const [first, rest] = [code[0], code.slice(1)];
    // A group is a letter from A to H, so W and L are never groups.
    if (first === "W") return t("admin.championships.games.winnerOf", { number: rest });
    if (first === "L") return t("admin.championships.games.loserOf", { number: rest });
    return t("admin.championships.games.placeOf", { group: first, place: rest });
  }

  return (
    <p className={cn(isWinner && "font-semibold")}>
      {team?.name ?? "?"}
      {!team && from && (
        <span className="text-text-secondary"> · {getSource(from)}</span>
      )}
    </p>
  );
}
