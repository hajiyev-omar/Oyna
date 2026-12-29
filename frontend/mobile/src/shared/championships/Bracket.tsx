import { useTranslation } from "react-i18next";
import { ScrollView, Text, useWindowDimensions, View } from "react-native";
import type { Game, TeamName } from "@/shared/api/championshipsApi";

const GAP = 8;
const ROW_HEIGHT = 86;

// Every round, from the first one to the final. A place is empty when a strong team starts one round later.
function getRounds(games: Game[]) {
  const winnerOf = (from: string | null) =>
    from?.startsWith("W") ? games.find((game) => `W${game.number}` === from) : undefined;

  const rounds: (Game | undefined)[][] = [];
  let round: (Game | undefined)[] = games.filter((game) => game.stage === "Final");
  while (round.some(Boolean)) {
    rounds.unshift(round);
    round = round.flatMap((game) => [winnerOf(game?.fromA ?? null), winnerOf(game?.fromB ?? null)]);
  }
  return rounds;
}

export function Bracket({ games }: { games: Game[] }) {
  const { t } = useTranslation();
  const rounds = getRounds(games);
  // Three rounds fit the screen, the next ones are scrolled to.
  const screen = useWindowDimensions().width - 40;
  const width = (screen - GAP * 2) / Math.min(Math.max(rounds.length, 2), 3);
  if (rounds.length === 0) return null;

  return (
    <ScrollView
      horizontal
      showsHorizontalScrollIndicator={false}
      contentContainerStyle={{ gap: GAP }}
    >
      {rounds.map((round, index) => (
        <View key={index} style={{ width }} className="gap-2">
          <Text className="text-center font-body-bold text-xs text-text-secondary">
            {t(`championships.stages.${round.find(Boolean)?.stage}`)}
          </Text>
          <View style={{ height: rounds[0].length * ROW_HEIGHT }}>
            {round.map((game, place) => (
              <View key={place} className="flex-1 justify-center">
                {game && <GameBox game={game} />}
              </View>
            ))}
          </View>
        </View>
      ))}
    </ScrollView>
  );
}

function GameBox({ game }: { game: Game }) {
  const { teamA, teamB, result, isLive } = game;

  return (
    <View
      className={`overflow-hidden rounded-[10px] bg-surface ${isLive ? "border-2 border-brand" : "border border-border"}`}
    >
      <TeamLine
        team={teamA}
        score={result?.scoreA}
        penalties={result?.penaltiesA}
        isWinner={!!teamA && result?.winnerTeamId === teamA.id}
      />
      <View className="h-px bg-surface-muted" />
      <TeamLine
        team={teamB}
        score={result?.scoreB}
        penalties={result?.penaltiesB}
        isWinner={!!teamB && result?.winnerTeamId === teamB.id}
      />
    </View>
  );
}

interface TeamLineProps {
  team: TeamName | null;
  score?: number;
  penalties?: number | null;
  isWinner: boolean;
}

function TeamLine({ team, score, penalties, isWinner }: TeamLineProps) {
  const style = isWinner ? "font-body-bold text-ink" : "font-body text-text-secondary";

  return (
    <View className="flex-row justify-between gap-1 px-2 py-1.5">
      <Text numberOfLines={1} className={`flex-1 text-xs ${style}`}>
        {team?.name ?? "?"}
      </Text>
      <Text className={`text-xs ${style}`}>
        {score ?? "–"}
        {typeof penalties === "number" && ` (${penalties})`}
      </Text>
    </View>
  );
}
