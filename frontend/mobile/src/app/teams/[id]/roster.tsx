import { router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import {
  useAnswerTeamRequestMutation,
  useGetTeamQuery,
  useGetTeamRequestsQuery,
  type TeamMember,
} from "@/shared/api/teamsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PlayerLink } from "@/shared/friends/PlayerLink";
import { MemberMenu } from "@/shared/teams/MemberMenu";
import { RoleBadge } from "@/shared/teams/RoleBadge";
import { AnswerButtons } from "@/shared/ui/AnswerButtons";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

// M-32
export default function RosterScreen() {
  const { t } = useTranslation();
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const [selected, setSelected] = useState<TeamMember>();
  const {
    data: team,
    error,
    refetch,
  } = useGetTeamQuery(
    { id, userId: user?.id ?? "" },
    { skip: !user, refetchOnMountOrArgChange: true, pollingInterval: 20_000 },
  );
  const myRole = team?.me.role;
  const isManager = myRole === "Captain" || myRole === "Deputy";
  const requests = useGetTeamRequestsQuery(id, {
    skip: !isManager,
    refetchOnMountOrArgChange: true,
    pollingInterval: 20_000,
  });

  if (!team) return <LoadState error={error} onRetry={refetch} />;

  const isFull = team.memberCount >= team.maxMembers;
  const waiting = isManager ? (requests.data?.items ?? []) : [];
  // A deputy can only remove ordinary players.
  const canChange = (member: TeamMember) =>
    myRole === "Captain"
      ? member.role !== "Captain"
      : myRole === "Deputy" && member.role === "Player";

  return (
    <Screen>
      <ScreenHeader
        title={t("teams.roster")}
        subtitle={`${team.name} · ${t("teams.places", { taken: team.memberCount, max: team.maxMembers })}`}
      >
        {isManager && !isFull && (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={t("teams.invite")}
            onPress={() => router.push({ pathname: "/teams/[id]/invite", params: { id } })}
            className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
          >
            <Icon name="invite" />
          </Pressable>
        )}
      </ScreenHeader>
      <View className="gap-3">
        {isManager && <ErrorText error={requests.error} />}
        {isManager && isFull && <Note tone="neutral">{t("teams.full")}</Note>}
        {waiting.length > 0 && (
          <>
            <Title>{`${t("requests.title")} · ${requests.data?.total}`}</Title>
            <View className="rounded-2xl border border-border bg-surface px-4 py-1">
              {waiting.map((player, index) => (
                <View
                  key={player.id}
                  className={index < waiting.length - 1 ? "border-b border-surface-muted" : ""}
                >
                  <PlayerLink player={player}>
                    <RequestAnswer teamId={id} player={player} />
                  </PlayerLink>
                </View>
              ))}
            </View>
          </>
        )}

        <Title>{t("rating.players")}</Title>
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          {team.members.map((member, index) => (
            <View
              key={member.id}
              className={index < team.members.length - 1 ? "border-b border-surface-muted" : ""}
            >
              <PlayerLink player={member}>
                <RoleBadge role={member.role} />
                {canChange(member) && (
                  <Pressable
                    accessibilityRole="button"
                    accessibilityLabel={`${t("lobby.more")}: ${member.name}`}
                    onPress={() => setSelected(member)}
                    className="-mr-2 h-11 w-11 items-center justify-center active:opacity-80"
                  >
                    <Icon name="more" />
                  </Pressable>
                )}
              </PlayerLink>
            </View>
          ))}
        </View>
      </View>
      {selected && (
        <MemberMenu
          teamId={id}
          member={selected}
          isCaptain={myRole === "Captain"}
          onClose={() => setSelected(undefined)}
        />
      )}
    </Screen>
  );
}

function RequestAnswer({
  teamId,
  player,
}: {
  teamId: string;
  player: { id: string; name: string };
}) {
  const [answerRequest, { isLoading, isSuccess, error }] = useAnswerTeamRequestMutation();

  return (
    <AnswerButtons
      name={player.name}
      // After success the row goes away together with the new list.
      disabled={isLoading || isSuccess}
      error={error}
      onAnswer={(answer) => answerRequest({ teamId, playerId: player.id, answer })}
    />
  );
}

const Title = ({ children }: { children: string }) => (
  <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
    {children}
  </Text>
);
