import { useLocalSearchParams } from "expo-router";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import {
  useConfirmSplitMutation,
  useGetMatchQuery,
  useSuggestSplitMutation,
  type Match,
  type MatchPlayer,
} from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { PlayerRow } from "@/shared/matches/PlayerRow";
import { averageRating, Sides } from "@/shared/matches/Sides";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Sheet } from "@/shared/ui/Sheet";

// With a smaller difference the sides are called even.
const EVEN_POINTS = 50;

export default function SplitScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const { data, error, refetch } = useGetMatchQuery(
    { id, userId: user?.id ?? "" },
    { skip: !user, pollingInterval: 20_000 },
  );

  if (!data || !user) return <LoadState error={error} onRetry={refetch} />;
  return <Split match={data} userId={user.id} />;
}

interface Plan {
  // Everyone else is on side A, also a player who joined a moment ago.
  sideB: string[];
  captainB: string | null;
}

const toPlan = ({ sideB }: NonNullable<Match["split"]>): Plan => ({
  sideB: sideB.playerIds,
  captainB: sideB.captainId,
});

function Split({ match, userId }: { match: Match; userId: string }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const [plan, setPlan] = useState(() => match.split && toPlan(match.split));
  const [player, setPlayer] = useState<MatchPlayer>();
  const [isCaptainOpen, setIsCaptainOpen] = useState(false);
  const [suggestSplit, suggestion] = useSuggestSplitMutation();
  const [confirmSplit, confirmation] = useConfirmSplitMutation();

  async function suggest() {
    confirmation.reset();
    const { data } = await suggestSplit(match.id);
    if (data) setPlan(toPlan(data));
  }

  // The first suggestion comes without a press.
  const isEmpty = !plan;
  useEffect(() => {
    if (!isEmpty) return;
    suggestSplit(match.id)
      .unwrap()
      .then(
        (split) => setPlan(toPlan(split)),
        () => {},
      );
  }, [isEmpty, match.id, suggestSplit]);

  if (!plan) return <LoadState error={suggestion.error} onRetry={suggest} />;

  const isOnB = (item: MatchPlayer) => plan.sideB.includes(item.id);
  const sideA = match.players.filter((item) => !isOnB(item));
  const sideB = match.players.filter(isOnB);
  // The captain of side B was moved or has left: the strongest player takes the place.
  const captainB =
    sideB.find((item) => item.id === plan.captainB) ??
    [...sideB].sort((a, b) => (b.rating ?? 0) - (a.rating ?? 0))[0];

  const canConfirm = !!captainB && Math.abs(sideA.length - sideB.length) <= 1;
  const [ratingA, ratingB] = [averageRating(sideA), averageRating(sideB)];
  const difference = ratingA === null || ratingB === null ? null : Math.abs(ratingA - ratingB);
  const isBusy = suggestion.isLoading || confirmation.isLoading;

  function move(item: MatchPlayer) {
    const sideIds = sideB.map(({ id }) => id);
    setPlan({
      captainB: captainB?.id ?? null,
      sideB: isOnB(item) ? sideIds.filter((id) => id !== item.id) : [...sideIds, item.id],
    });
    setPlayer(undefined);
  }

  function makeCaptain(item: MatchPlayer) {
    setPlan({ sideB: sideB.map(({ id }) => id), captainB: item.id });
    setPlayer(undefined);
    setIsCaptainOpen(false);
  }

  async function confirm(captainId: string) {
    const { error } = await confirmSplit({
      matchId: match.id,
      sideA: sideA.map(({ id }) => id),
      sideB: sideB.map(({ id }) => id),
      captainB: captainId,
    });
    if (!error) goBack();
  }

  return (
    <>
      <Screen
        footer={
          <>
            <ErrorText error={confirmation.error ?? suggestion.error} />
            <View className="flex-row gap-2">
              <View className="flex-1">
                <Button
                  variant="outline"
                  icon="refresh"
                  title={t("split.again")}
                  disabled={isBusy}
                  onPress={suggest}
                />
              </View>
              <View className="flex-1">
                <Button
                  title={t("split.confirm")}
                  disabled={!canConfirm || isBusy}
                  onPress={() => captainB && confirm(captainB.id)}
                />
              </View>
            </View>
          </>
        }
      >
        <ScreenHeader
          title={t("split.title")}
          subtitle={`${dayLabel(match.startsAt)} · ${t("newMatch.players", { value: match.players.length })}`}
        />
        <View className="gap-3.5">
          {!canConfirm ? (
            <Note tone="warning">{t("split.uneven")}</Note>
          ) : difference === null ? (
            <Note tone="neutral">{t("split.unknown")}</Note>
          ) : difference <= EVEN_POINTS ? (
            <Note tone="success">{t("split.even", { value: difference })}</Note>
          ) : (
            <Note tone="neutral">{t("split.difference", { value: difference })}</Note>
          )}
          <Sides
            sideA={sideA}
            sideB={sideB}
            captainB={captainB}
            userId={userId}
            onPlayerPress={setPlayer}
            onCaptainPress={() => setIsCaptainOpen(true)}
          />
          <Text className="text-center font-body text-xs text-text-secondary">
            {t("split.hint")}
          </Text>
        </View>
      </Screen>

      <Sheet isOpen={!!player} onClose={() => setPlayer(undefined)}>
        {player && (
          <View className="gap-3 pb-2">
            <PlayerRow player={player} />
            <Button title={t("split.move")} onPress={() => move(player)} />
            {isOnB(player) && player.id !== captainB?.id && (
              <Button
                variant="outline"
                title={t("split.makeCaptain")}
                onPress={() => makeCaptain(player)}
              />
            )}
          </View>
        )}
      </Sheet>

      <Sheet isOpen={isCaptainOpen} onClose={() => setIsCaptainOpen(false)}>
        <Text accessibilityRole="header" className="font-heading text-2xl leading-8 text-ink">
          {t("split.captainB")}
        </Text>
        {sideB.map((item) => (
          <Pressable
            key={item.id}
            accessibilityRole="radio"
            accessibilityLabel={item.name}
            accessibilityState={{ checked: item.id === captainB?.id }}
            onPress={() => makeCaptain(item)}
            className="border-b border-surface-muted active:opacity-80"
          >
            <PlayerRow player={item}>
              {item.id === captainB?.id && <Icon name="check" size={20} color="#187a41" />}
            </PlayerRow>
          </Pressable>
        ))}
      </Sheet>
    </>
  );
}
