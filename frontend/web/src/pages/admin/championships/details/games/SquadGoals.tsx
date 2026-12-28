import { useTranslation } from "react-i18next";
import { useGetApplicationQuery } from "@/shared/api/championshipsApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";

// How many goals every player scored, by the id of the player
export type Goals = Record<string, number>;

interface Props {
  championshipId: string;
  applicationId: string;
  goals: Goals;
  onChange: (goals: Goals) => void;
}

export function SquadGoals({
  championshipId,
  applicationId,
  goals,
  onChange,
}: Props) {
  const { t } = useTranslation();
  const { data, isError, refetch } = useGetApplicationQuery({
    championshipId,
    applicationId,
  });

  if (!data)
    return isError ? (
      <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
    ) : (
      <Loading />
    );

  return (
    <fieldset className="min-w-0 rounded-xl border px-4 py-3">
      <legend className="px-1 font-semibold">{data.team.name}</legend>
      {data.squad.map((player) => (
        <label
          key={player.id}
          className="flex items-center justify-between gap-3 py-1"
        >
          {player.name}
          <input
            type="number"
            min={0}
            max={99}
            placeholder="0"
            value={goals[player.id] || ""}
            onChange={(e) =>
              onChange({ ...goals, [player.id]: Number(e.target.value) })
            }
            className="h-9 w-16 rounded-lg border bg-surface px-2 text-right pointer-coarse:h-11"
          />
        </label>
      ))}
    </fieldset>
  );
}
