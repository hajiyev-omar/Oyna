import { uuid } from "expo";
import { useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import {
  useApplyToChampionshipMutation,
  useGetChampionshipQuery,
  useGetSquadPlayersQuery,
  type Championship,
  type SquadPlayer,
} from "@/shared/api/championshipsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useChampionshipText } from "@/shared/championships/useChampionshipText";
import { formatRating } from "@/shared/lib/format";
import { PlayerRow } from "@/shared/matches/PlayerRow";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function ApplyScreen() {
  const { id, teamId } = useLocalSearchParams<{ id: string; teamId: string }>();
  const { user } = useAuth();
  const championship = useGetChampionshipQuery(
    { id, userId: user?.id ?? "", teamId },
    { skip: !user },
  );
  const squad = useGetSquadPlayersQuery({ id, teamId }, { refetchOnMountOrArgChange: true });

  if (!championship.data || !squad.data) {
    return (
      <LoadState
        error={championship.error ?? squad.error}
        onRetry={() => {
          championship.refetch();
          squad.refetch();
        }}
      />
    );
  }
  return <SquadForm item={championship.data} teamId={teamId} {...squad.data} />;
}

interface Props {
  item: Championship;
  teamId: string;
  squadSize: number;
  players: SquadPlayer[];
}

// M-44
function SquadForm({ item, teamId, squadSize, players }: Props) {
  const { t } = useTranslation();
  const text = useChampionshipText();
  const [selected, setSelected] = useState<string[]>([]);
  // One id for the form: a repeat after a lost answer gives the same application.
  const [requestId] = useState(() => uuid.v4());
  const [apply, { isLoading, error }] = useApplyToChampionshipMutation();

  // A chosen player could have left the team or gone to another squad since then.
  const chosen = players.filter((player) => !player.isTaken && selected.includes(player.id));
  const left = squadSize - chosen.length;
  const { entryFeeMinor } = item;

  function toggle(playerId: string) {
    const ids = chosen.map((player) => player.id);
    setSelected(ids.includes(playerId) ? ids.filter((id) => id !== playerId) : [...ids, playerId]);
  }

  async function send() {
    const { data } = await apply({
      id: item.id,
      requestId,
      teamId,
      playerIds: chosen.map((player) => player.id),
    });
    if (data) goBack();
  }

  return (
    <Screen
      footer={
        <>
          <ErrorText error={error} />
          <View className="flex-row items-center justify-between">
            <Text className="font-body text-sm text-text-secondary">{t("championships.fee")}</Text>
            <Text className="font-body-bold text-base text-ink">
              {entryFeeMinor ? `${formatRating(entryFeeMinor / 100)} AZN` : t("championships.free")}
            </Text>
          </View>
          <Button
            title={
              left > 0 ? t("championships.chooseMore", { value: left }) : t("championships.send")
            }
            disabled={left > 0 || isLoading}
            onPress={send}
          />
        </>
      }
    >
      <ScreenHeader
        title={t("championships.chooseSquad")}
        subtitle={[text.name(item), item.team?.name].filter(Boolean).join(" · ")}
      />
      <View className="gap-3">
        <Note tone={left > 0 ? "warning" : "success"} icon={left > 0 ? "info" : "check"}>
          {t("championships.chosen", { size: squadSize, value: chosen.length })}
        </Note>
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          {players.map((player, index) => {
            const isChosen = chosen.includes(player);
            const isDisabled = player.isTaken || (left === 0 && !isChosen);
            return (
              <Pressable
                key={player.id}
                accessibilityRole="checkbox"
                accessibilityLabel={player.name}
                accessibilityState={{ checked: isChosen, disabled: isDisabled }}
                disabled={isDisabled}
                onPress={() => toggle(player.id)}
                className={`active:opacity-80 ${index < players.length - 1 ? "border-b border-surface-muted" : ""} ${isDisabled ? "opacity-60" : ""}`}
              >
                <PlayerRow player={player}>
                  {player.isTaken ? (
                    <View className="h-[26px] justify-center rounded-lg bg-danger-soft px-2.5">
                      <Text className="font-body-bold text-xs text-danger">
                        {t("championships.taken")}
                      </Text>
                    </View>
                  ) : (
                    <Checkbox checked={isChosen} />
                  )}
                </PlayerRow>
              </Pressable>
            );
          })}
        </View>
      </View>
    </Screen>
  );
}
