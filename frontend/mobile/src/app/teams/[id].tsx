import { router, useFocusEffect, useLocalSearchParams } from "expo-router";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import {
  useAnswerTeamInvitationMutation,
  useGetTeamQuery,
  useJoinTeamMutation,
  useLeaveTeamMutation,
  type Team,
} from "@/shared/api/teamsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PlayerLink } from "@/shared/friends/PlayerLink";
import { formatRating } from "@/shared/lib/format";
import { RoleBadge } from "@/shared/teams/RoleBadge";
import { TeamLogo } from "@/shared/teams/TeamLogo";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Sheet } from "@/shared/ui/Sheet";

export default function TeamScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const { data, error, refetch } = useGetTeamQuery({ id, userId: user?.id ?? "" }, { skip: !user });

  if (!data) return <LoadState error={error} onRetry={refetch} />;
  return <TeamPage team={data} refetch={refetch} />;
}

// M-31
function TeamPage({ team, refetch }: { team: Team; refetch: () => void }) {
  const { t } = useTranslation();
  const [isLeaving, setIsLeaving] = useState(false);
  const { role, membership, requestCount } = team.me;
  const isManager = role === "Captain" || role === "Deputy";

  // Requests and answers come while the screen is in the background.
  useFocusEffect(
    useCallback(() => {
      refetch();
    }, [refetch]),
  );

  const open = (pathname: "/teams/[id]/edit" | "/teams/[id]/roster") =>
    router.push({ pathname, params: { id: team.id } });

  return (
    <Screen footer={membership === "Member" ? undefined : <JoinButtons team={team} />}>
      <ScreenHeader
        title={team.name}
        subtitle={`${t("teams.team")} · ${team.district} · ${team.format.replace("x", "×")}`}
      >
        {role && (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={t(role === "Captain" ? "teams.edit" : "teams.leave")}
            onPress={() => (role === "Captain" ? open("/teams/[id]/edit") : setIsLeaving(true))}
            className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
          >
            <Icon name={role === "Captain" ? "edit" : "exit"} />
          </Pressable>
        )}
      </ScreenHeader>
      <View className="gap-3">
        <RatingCard team={team} />

        <View className="flex-row items-center justify-between">
          <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
            {t("teams.roster")} · {team.memberCount}
          </Text>
          {isManager && (
            <Pressable
              accessibilityRole="button"
              hitSlop={12}
              onPress={() => open("/teams/[id]/roster")}
              className="flex-row items-center gap-2 active:opacity-80"
            >
              {!!requestCount && (
                <View className="h-[26px] justify-center rounded-lg bg-brand-soft px-2.5">
                  <Text className="font-body-bold text-xs text-brand-pressed">
                    {t("requests.count", { value: requestCount })}
                  </Text>
                </View>
              )}
              <Text className="font-body-bold text-sm text-brand">{t("teams.manage")}</Text>
            </Pressable>
          )}
        </View>
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          {team.members.map((member, index) => (
            <View
              key={member.id}
              className={index < team.members.length - 1 ? "border-b border-surface-muted" : ""}
            >
              <PlayerLink player={member}>
                <RoleBadge role={member.role} />
              </PlayerLink>
            </View>
          ))}
        </View>
      </View>
      <LeaveTeam team={team} isOpen={isLeaving} onClose={() => setIsLeaving(false)} />
    </Screen>
  );
}

const results = {
  Win: { box: "bg-brand-soft", text: "text-brand-pressed" },
  Draw: { box: "bg-surface-muted", text: "text-text-secondary" },
  Loss: { box: "bg-danger-soft", text: "text-danger" },
};

function RatingCard({ team }: { team: Team }) {
  const { t } = useTranslation();
  const { matches, wins, draws, losses, last } = team.record;

  return (
    <View className="gap-3 rounded-2xl bg-ink p-4">
      <View className="flex-row items-center gap-3.5">
        <TeamLogo team={team} size={56} tone="brand" />
        <View className="flex-1">
          <Text className="font-body text-sm text-on-night">{t("home.rating")}</Text>
          <Text className="font-heading text-[32px] leading-10 text-lime">
            {team.rating === null ? t("teams.new") : formatRating(team.rating)}
          </Text>
        </View>
        {team.place !== null && (
          <View className="items-end">
            <Text className="font-body-bold text-2xl leading-8 text-surface">#{team.place}</Text>
            <Text className="font-body text-xs text-on-night">{t("teams.place")}</Text>
          </View>
        )}
      </View>
      <View className="h-px bg-night-border" />
      {matches > 0 && (
        <>
          <View className="flex-row items-center justify-between gap-2">
            <Text className="flex-1 font-body text-sm text-on-night">{t("teams.last")}</Text>
            <View className="flex-row gap-1">
              {last.map((result, index) => (
                <View
                  key={index}
                  accessible
                  accessibilityLabel={t(`teams.results.${result}`)}
                  className={`h-7 w-7 items-center justify-center rounded-lg ${results[result].box}`}
                >
                  <Text className={`font-body-bold text-xs ${results[result].text}`}>
                    {t(`teams.letters.${result}`)}
                  </Text>
                </View>
              ))}
            </View>
          </View>
          <Text className="font-body text-[13px] leading-4 text-on-night">
            {t("teams.record", { matches, wins, draws, losses })}
          </Text>
        </>
      )}
      {team.rating === null && (
        <Text className="font-body text-sm text-on-night">{t("teams.newHint")}</Text>
      )}
    </View>
  );
}

function JoinButtons({ team }: { team: Team }) {
  const { t } = useTranslation();
  const [join, joining] = useJoinTeamMutation();
  const [answerInvitation, answering] = useAnswerTeamInvitationMutation();
  const { membership } = team.me;

  if (membership === "RequestSent") return <Note tone="success">{t("teams.requestSent")}</Note>;

  if (membership === "Invited") {
    return (
      <>
        <Text className="font-body text-sm text-text-secondary">
          {t("teams.invitesYou", { name: team.name })}
        </Text>
        <ErrorText error={answering.error} />
        <Button
          title={t("teams.join")}
          disabled={answering.isLoading}
          onPress={() => answerInvitation({ teamId: team.id, answer: "accept" })}
        />
        <Button
          variant="text"
          title={t("requests.decline")}
          disabled={answering.isLoading}
          onPress={() => answerInvitation({ teamId: team.id, answer: "decline" })}
        />
      </>
    );
  }

  if (team.memberCount >= team.maxMembers) return <Note tone="neutral">{t("teams.full")}</Note>;
  if (team.joinPolicy === "ByInvitation") {
    return <Note tone="neutral">{t("teams.onlyInvited")}</Note>;
  }
  return (
    <>
      <ErrorText error={joining.error} />
      <Button
        title={t(team.joinPolicy === "Everyone" ? "teams.join" : "teams.ask")}
        disabled={joining.isLoading}
        onPress={() => join(team.id)}
      />
    </>
  );
}

function LeaveTeam({
  team,
  isOpen,
  onClose,
}: {
  team: Team;
  isOpen: boolean;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [leaveTeam, { isLoading, error }] = useLeaveTeamMutation();

  async function leave() {
    const result = await leaveTeam(team.id);
    if (!result.error) onClose();
  }

  return (
    <Sheet isOpen={isOpen} onClose={onClose}>
      <View className="gap-3 pb-1">
        <Text className="font-body-bold text-lg leading-6 text-ink">
          {t("teams.leaveTitle", { name: team.name })}
        </Text>
        <Text className="font-body text-sm text-text-secondary">{t("teams.leaveText")}</Text>
        <ErrorText error={error} />
        <Button variant="danger" title={t("teams.leave")} disabled={isLoading} onPress={leave} />
      </View>
    </Sheet>
  );
}
