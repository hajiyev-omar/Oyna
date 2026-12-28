import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { Championship, Game } from "@/shared/api/types";
import { formatDateTime, formatScore } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { SmallButton } from "@/shared/ui/small-button";
import { ResultForm } from "./ResultForm";
import { SlotForm } from "./SlotForm";
import { TeamName } from "./TeamName";

interface Props {
  championship: Championship;
  game: Game;
}

export function GameRow({ championship, game }: Props) {
  const { t } = useTranslation();
  const [openForm, setOpenForm] = useState<"slot" | "result">();

  const { status } = championship;
  const { teamA, teamB, slot, pendingSlot, result } = game;
  const winner = result?.winnerTeamId;

  const canPlan = (status === "Closed" || status === "Running") && !result;
  const canSetResult =
    (status === "Running" || status === "Finished") && teamA && teamB;

  function toggle(form: "slot" | "result") {
    setOpenForm(openForm === form ? undefined : form);
  }
  const close = () => setOpenForm(undefined);

  return (
    <>
      <tr>
        <td>
          <p>№ {game.number}</p>
          {game.group && (
            <p className="text-xs text-text-secondary">
              {championship.form.system !== "League" && `${game.group} · `}
              {t("admin.championships.games.round", { round: game.round })}
            </p>
          )}
        </td>
        <td>
          <TeamName
            team={teamA}
            from={game.fromA}
            isWinner={!!winner && winner === teamA?.id}
          />
          <TeamName
            team={teamB}
            from={game.fromB}
            isWinner={!!winner && winner === teamB?.id}
          />
        </td>
        <td>
          {slot ? (
            <>
              <p>{formatDateTime(slot.startsAt)}</p>
              <p className="text-xs text-text-secondary">
                {slot.complexName} · {slot.fieldName}
              </p>
            </>
          ) : (
            "—"
          )}
          {pendingSlot && (
            <Badge tone="warning">
              {t("admin.championships.games.pending", {
                time: formatDateTime(pendingSlot.startsAt),
              })}
            </Badge>
          )}
          {game.slotProblem && (
            <p role="alert" className="text-xs whitespace-normal text-danger">
              {t("admin.championships.games.notPlanned")}{" "}
              {t(`errors.Championships.${game.slotProblem}`)}
            </p>
          )}
        </td>
        <td>
          {result && <p className="font-semibold">{formatScore(result)}</p>}
          {result && result.penaltiesA !== null && (
            <p className="text-xs text-text-secondary">
              {t("admin.championships.games.penalties")}: {result.penaltiesA} :{" "}
              {result.penaltiesB}
            </p>
          )}
          {result?.kind === "Technical" && (
            <Badge tone="neutral">
              {t("admin.championships.games.kinds.Technical")}
            </Badge>
          )}
          {game.isLive && (
            <Badge tone="success">{t("admin.championships.games.live")}</Badge>
          )}
          {!result && !game.isLive && "—"}
        </td>
        <td>
          <div className="flex justify-end gap-2">
            {canPlan && (
              <SmallButton variant="outline" onClick={() => toggle("slot")}>
                {t("admin.championships.games.time")}
              </SmallButton>
            )}
            {canSetResult && (
              <SmallButton variant="outline" onClick={() => toggle("result")}>
                {t("admin.championships.games.result")}
              </SmallButton>
            )}
          </div>
        </td>
      </tr>
      {openForm && (
        <tr>
          <td colSpan={5} className="whitespace-normal">
            {openForm === "slot" && canPlan && (
              <SlotForm championship={championship} game={game} onDone={close} />
            )}
            {openForm === "result" && canSetResult && (
              <ResultForm
                championship={championship}
                game={game}
                teamA={teamA}
                teamB={teamB}
                onDone={close}
              />
            )}
          </td>
        </tr>
      )}
    </>
  );
}
