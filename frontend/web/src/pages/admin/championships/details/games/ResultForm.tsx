import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  useRemoveGameResultMutation,
  useSaveGameResultMutation,
} from "@/shared/api/gamesApi";
import type { Championship, Game, GameResult } from "@/shared/api/types";
import { Select } from "@/shared/ui/select";
import { SmallButton } from "@/shared/ui/small-button";
import { FormError } from "../../components/FormError";
import { NumberField } from "../../components/NumberField";
import { SquadGoals, type Goals } from "./SquadGoals";

type Team = { id: string; name: string };

interface Props {
  championship: Championship;
  game: Game;
  teamA: Team;
  teamB: Team;
  onDone: () => void;
}

export function ResultForm({
  championship,
  game,
  teamA,
  teamB,
  onDone,
}: Props) {
  const { t } = useTranslation();
  const { result } = game;
  const played = result?.kind === "Played" ? result : null;

  // The number the admin saw when the form was opened, see "resultNo" in the types.
  const [resultNo] = useState(game.resultNo);
  const [kind, setKind] = useState<GameResult["kind"]>(result?.kind ?? "Played");
  const [scoreA, setScoreA] = useState(played?.scoreA ?? null);
  const [scoreB, setScoreB] = useState(played?.scoreB ?? null);
  const [penaltiesA, setPenaltiesA] = useState(played?.penaltiesA ?? null);
  const [penaltiesB, setPenaltiesB] = useState(played?.penaltiesB ?? null);
  const [goals, setGoals] = useState<Goals>(
    Object.fromEntries(played?.goals.map((g) => [g.playerId, g.count]) ?? []),
  );
  const [loserTeamId, setLoserTeamId] = useState(() => {
    if (result?.kind !== "Technical") return "";
    return result.winnerTeamId === teamA.id ? teamB.id : teamA.id;
  });

  const [save, saving] = useSaveGameResultMutation();
  const [remove, removing] = useRemoveGameResultMutation();

  const ids = { championshipId: championship.id, gameId: game.id };
  const isLoading = saving.isLoading || removing.isLoading;
  const isPlayed = kind === "Played";
  const needsPenalties =
    isPlayed && game.stage !== "Group" && scoreA !== null && scoreA === scoreB;

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const { error } = await save({
      ...ids,
      resultNo,
      kind,
      scoreA: isPlayed ? scoreA : null,
      scoreB: isPlayed ? scoreB : null,
      penaltiesA: needsPenalties ? penaltiesA : null,
      penaltiesB: needsPenalties ? penaltiesB : null,
      goals: isPlayed
        ? Object.entries(goals).flatMap(([playerId, count]) =>
            count ? [{ playerId, count }] : [],
          )
        : [],
      loserTeamId: isPlayed ? null : loserTeamId,
    });
    if (!error) onDone();
  }

  async function handleRemove() {
    if (!window.confirm(t("admin.championships.games.removeQuestion"))) return;
    const { error } = await remove({ ...ids, resultNo });
    if (!error) onDone();
  }

  return (
    <form onSubmit={handleSubmit} className="flex max-w-200 flex-col gap-4 py-2">
      <Select
        label={t("admin.championships.games.kind")}
        value={kind}
        onChange={(e) => setKind(e.target.value as GameResult["kind"])}
      >
        <option value="Played">
          {t("admin.championships.games.kinds.Played")}
        </option>
        <option value="Technical">
          {t("admin.championships.games.kinds.Technical")}
        </option>
      </Select>

      {isPlayed ? (
        <>
          <div className="grid grid-cols-2 gap-4">
            <NumberField
              label={teamA.name}
              required
              min={0}
              max={99}
              value={scoreA}
              onChange={setScoreA}
            />
            <NumberField
              label={teamB.name}
              required
              min={0}
              max={99}
              value={scoreB}
              onChange={setScoreB}
            />
          </div>

          {needsPenalties && (
            <div className="grid grid-cols-2 gap-4">
              <NumberField
                label={`${t("admin.championships.games.penalties")} · ${teamA.name}`}
                required
                min={0}
                max={99}
                value={penaltiesA}
                onChange={setPenaltiesA}
              />
              <NumberField
                label={`${t("admin.championships.games.penalties")} · ${teamB.name}`}
                required
                min={0}
                max={99}
                value={penaltiesB}
                onChange={setPenaltiesB}
              />
            </div>
          )}

          <p className="text-text-secondary">
            {t("admin.championships.games.goalsHint")}
          </p>
          <div className="grid items-start gap-4 sm:grid-cols-2">
            {[game.applicationA, game.applicationB].map(
              (applicationId) =>
                applicationId && (
                  <SquadGoals
                    key={applicationId}
                    championshipId={championship.id}
                    applicationId={applicationId}
                    goals={goals}
                    onChange={setGoals}
                  />
                ),
            )}
          </div>
        </>
      ) : (
        <Select
          label={t("admin.championships.games.loser")}
          required
          value={loserTeamId}
          onChange={(e) => setLoserTeamId(e.target.value)}
        >
          <option value="">—</option>
          <option value={teamA.id}>{teamA.name}</option>
          <option value={teamB.id}>{teamB.name}</option>
        </Select>
      )}

      <FormError error={saving.error ?? removing.error} />

      <div className="flex flex-wrap gap-2">
        <SmallButton type="submit" disabled={isLoading}>
          {t("admin.championships.save")}
        </SmallButton>
        {result && championship.status === "Running" && (
          <SmallButton
            variant="dangerOutline"
            disabled={isLoading}
            onClick={handleRemove}
          >
            {t("admin.championships.games.remove")}
          </SmallButton>
        )}
      </div>
    </form>
  );
}
