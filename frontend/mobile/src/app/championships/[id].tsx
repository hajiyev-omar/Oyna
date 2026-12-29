import { router, useFocusEffect, useIsFocused, useLocalSearchParams } from "expo-router";
import { StatusBar } from "expo-status-bar";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  useGetChampionshipQuery,
  useWithdrawApplicationMutation,
  type Championship,
  type Requirement,
} from "@/shared/api/championshipsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useChampionshipText } from "@/shared/championships/useChampionshipText";
import { formatRating } from "@/shared/lib/format";
import { Button } from "@/shared/ui/Button";
import { Chip } from "@/shared/ui/Chip";
import { Icon } from "@/shared/ui/Icon";
import { InfoRow } from "@/shared/ui/InfoRow";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { goBack } from "@/shared/ui/ScreenHeader";
import { Sheet } from "@/shared/ui/Sheet";

export default function ChampionshipScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const [teamId, setTeamId] = useState<string>();
  const { data, error, refetch } = useGetChampionshipQuery(
    { id, userId: user?.id ?? "", teamId },
    { skip: !user },
  );

  if (!data) return <LoadState error={error} onRetry={refetch} />;
  return <Details item={data} onTeam={setTeamId} refetch={refetch} />;
}

interface Props {
  item: Championship;
  onTeam: (teamId: string) => void;
  refetch: () => void;
}

// M-43
function Details({ item, onTeam, refetch }: Props) {
  const { t } = useTranslation();
  const [isWithdrawing, setIsWithdrawing] = useState(false);
  const isFocused = useIsFocused();
  const { team, status, entryFeeMinor } = item;
  const application = team?.application;
  const isRegistration = status === "Registration";
  // The application still counts, so its team does not need the requirements any more.
  const isIn = application?.status === "Waiting" || application?.status === "Approved";

  // An answer to the application comes while the screen is in the background.
  useFocusEffect(
    useCallback(() => {
      refetch();
    }, [refetch]),
  );

  const footer = item.draw ? (
    <Button
      icon="trophy"
      title={t("championships.games")}
      onPress={() =>
        router.push({ pathname: "/championships/[id]/games", params: { id: item.id } })
      }
    />
  ) : team && application?.status === "Waiting" ? (
    <Button
      variant="outline"
      title={t("championships.withdraw")}
      onPress={() => setIsWithdrawing(true)}
    />
  ) : team && isRegistration && !isIn ? (
    <Button
      title={t(team.cannotApply === "Full" ? "championships.statuses.Full" : "championships.apply")}
      disabled={!!team.cannotApply}
      onPress={() =>
        router.push({
          pathname: "/championships/[id]/apply",
          params: { id: item.id, teamId: team.id },
        })
      }
    />
  ) : undefined;

  return (
    <Screen footer={footer}>
      {/* The next screens are light, and this one stays under them. */}
      {isFocused && <StatusBar style="light" />}
      <Hero item={item} />
      <View className="gap-3 pt-4">
        {status === "Cancelled" && (
          <Note tone="danger">
            {[t("championships.cancelled"), item.cancelReason].filter(Boolean).join(" ")}
          </Note>
        )}

        {item.myTeams.length > 1 && team && (
          <View className="flex-row flex-wrap gap-2">
            {item.myTeams.map((mine) => (
              <Chip
                key={mine.id}
                title={mine.name}
                selected={mine.id === team.id}
                onPress={() => onTeam(mine.id)}
              />
            ))}
          </View>
        )}
        {team && application && application.status !== "Withdrawn" && status !== "Cancelled" && (
          <Note
            tone={
              application.status === "Rejected"
                ? "danger"
                : application.status === "Waiting"
                  ? "warning"
                  : "success"
            }
          >
            {[
              t(`championships.applications.${application.status}`, { name: team.name }),
              application.rejectReason,
            ]
              .filter(Boolean)
              .join(" ")}
          </Note>
        )}
        {team && isRegistration && !isIn && (
          <>
            <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
              {t("championships.isSuitable", { name: team.name })}
            </Text>
            <View className="gap-3 rounded-2xl border border-border bg-surface px-4 py-3.5">
              {team.requirements.map((requirement) => (
                <RequirementRow key={requirement.code} requirement={requirement} />
              ))}
            </View>
          </>
        )}
        {!team && isRegistration && <Note tone="neutral">{t("championships.onlyCaptain")}</Note>}

        {item.winner && (
          <View className="rounded-2xl border border-border bg-surface px-4 py-1">
            <InfoRow title={t("championships.winner")} value={item.winner.name} />
            <InfoRow title={t("championships.places.second")} value={item.second?.name ?? "—"} />
            <InfoRow
              isLast
              title={t("championships.places.third")}
              value={item.third?.name ?? "—"}
            />
          </View>
        )}

        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <InfoRow
            title={t("championships.system")}
            value={t(`championships.systems.${item.system}`, { value: item.plannedGroups })}
          />
          <InfoRow title={t("championships.seats")} value={`${item.teams} / ${item.places}`} />
          <InfoRow
            title={t("championships.squad")}
            value={t("newMatch.players", { value: item.squadSize })}
          />
          <InfoRow
            title={t("championships.where")}
            value={item.complexes.map((complex) => complex.name).join(", ")}
          />
          <InfoRow
            isLast
            title={t("championships.fee")}
            value={
              entryFeeMinor
                ? `${formatRating(entryFeeMinor / 100)} AZN · ${t("championships.paidToOrganizer")}`
                : t("championships.free")
            }
          />
        </View>
      </View>
      {team && application && (
        <Withdraw
          championshipId={item.id}
          applicationId={application.id}
          teamName={team.name}
          isOpen={isWithdrawing}
          onClose={() => setIsWithdrawing(false)}
        />
      )}
    </Screen>
  );
}

function Hero({ item }: { item: Championship }) {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const text = useChampionshipText();
  const prizes = (["first", "second", "third"] as const).filter((place) => item.prizesMinor[place]);
  const details = [
    item.format.replace("x", "×"),
    text.dates(item),
    t("championships.complexCount", { value: item.complexes.length }),
  ];

  return (
    // The dark background goes to the edges of the screen, over the padding of Screen.
    <View
      className="-mx-5 gap-3 bg-ink px-5 pb-5"
      style={{ marginTop: -top - 16, paddingTop: top + 16 }}
    >
      <View className="flex-row items-center justify-between">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("common.back")}
          onPress={goBack}
          className="h-11 w-11 items-center justify-center rounded-full bg-night-surface active:opacity-80"
        >
          <Icon name="back" color="#fcfdfb" />
        </Pressable>
        <View className="h-[26px] justify-center rounded-lg bg-lime px-2.5">
          <Text className="font-body-bold text-xs text-ink">
            {item.isOpen
              ? t("championships.until", { day: text.day(item.registrationUntil) })
              : text.status(item)}
          </Text>
        </View>
      </View>
      <View className="flex-row items-center gap-3.5">
        <View className="h-[52px] w-[52px] items-center justify-center rounded-2xl bg-brand">
          <Icon name="trophy" size={26} color="#b8e94a" />
        </View>
        <View className="flex-1">
          <Text
            accessibilityRole="header"
            className="font-body-bold text-[22px] leading-7 text-surface"
          >
            {text.name(item)}
          </Text>
          <Text className="font-body text-sm text-on-night">{details.join(" · ")}</Text>
        </View>
      </View>
      {prizes.length > 0 && (
        <View className="flex-row">
          {prizes.map((place, index) => (
            <View key={place} className="flex-1 items-center gap-0.5">
              <Text className="font-heading text-2xl leading-8 text-lime">
                {formatRating((item.prizesMinor[place] ?? 0) / 100)}
              </Text>
              <Text className="text-center font-body text-xs text-on-night">
                {t(`championships.places.${place}`)}
                {index === 0 && ", AZN"}
              </Text>
            </View>
          ))}
        </View>
      )}
    </View>
  );
}

function RequirementRow({ requirement }: { requirement: Requirement }) {
  const { t } = useTranslation();
  const { code, isMet, needed, current } = requirement;

  return (
    <View
      accessible
      accessibilityLabel={`${t(`championships.requirements.${code}`, { value: needed })}: ${t(isMet ? "championships.met" : "championships.notMet")}`}
      className="flex-row items-center gap-2.5"
    >
      <Icon name={isMet ? "done" : "cancel"} size={20} color={isMet ? "#187a41" : "#8e3329"} />
      <Text className="flex-1 font-body text-[15px] text-ink">
        {t(`championships.requirements.${code}`, {
          value: needed === null ? "" : formatRating(needed),
        })}
      </Text>
      {code !== "CorporateTeam" && (
        <Text className="font-body text-sm text-text-secondary">
          {current === null
            ? t("teams.new")
            : code === "FreePlayers"
              ? `${current} / ${needed}`
              : formatRating(current)}
        </Text>
      )}
    </View>
  );
}

interface WithdrawProps {
  championshipId: string;
  applicationId: string;
  teamName: string;
  isOpen: boolean;
  onClose: () => void;
}

function Withdraw({ championshipId, applicationId, teamName, isOpen, onClose }: WithdrawProps) {
  const { t } = useTranslation();
  const [withdraw, { isLoading, error }] = useWithdrawApplicationMutation();

  async function confirm() {
    const result = await withdraw({ id: championshipId, applicationId });
    if (!result.error) onClose();
  }

  return (
    <Sheet isOpen={isOpen} onClose={onClose}>
      <View className="gap-3 pb-1">
        <Text className="font-body-bold text-lg leading-6 text-ink">
          {t("championships.withdrawTitle", { name: teamName })}
        </Text>
        <Text className="font-body text-sm text-text-secondary">
          {t("championships.withdrawText")}
        </Text>
        <ErrorText error={error} />
        <Button
          variant="danger"
          title={t("championships.withdraw")}
          disabled={isLoading}
          onPress={confirm}
        />
      </View>
    </Sheet>
  );
}
