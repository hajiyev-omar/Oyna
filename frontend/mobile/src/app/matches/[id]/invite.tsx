import type { SerializedError } from "@reduxjs/toolkit";
import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, Pressable, Text, View } from "react-native";
import { useGetFriendsInfiniteQuery } from "@/shared/api/friendsApi";
import {
  useGetMatchQuery,
  useInvitePlayersMutation,
  useWriteInFriendMutation,
  type InvitedPlayer,
  type Match,
} from "@/shared/api/matchesApi";
import { useGetMyTeamsQuery } from "@/shared/api/teamsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { bakuDay, bakuTime, dayName, formatDay } from "@/shared/lib/format";
import { InviteLinkCard } from "@/shared/matches/InviteLinkCard";
import { PlayerRow } from "@/shared/matches/PlayerRow";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function InviteScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const { data, error, refetch } = useGetMatchQuery(
    { id, userId: user?.id ?? "" },
    { skip: !user, pollingInterval: 20_000 },
  );

  if (!data || !user) return <LoadState error={error} onRetry={refetch} />;
  return <Invite match={data} userId={user.id} />;
}

type Membership = InvitedPlayer["membership"];
type RequestError = FetchBaseQueryError | SerializedError;

function Invite({ match, userId }: { match: Match; userId: string }) {
  const { t } = useTranslation();
  const [selected, setSelected] = useState<string[]>([]);
  // What the server said about the players after they were invited or written in.
  const [states, setStates] = useState<Record<string, Membership>>({});
  const [failed, setFailed] = useState<Record<string, RequestError>>({});
  const [invitedTeams, setInvitedTeams] = useState<string[]>([]);
  const [invitePlayers, invitation] = useInvitePlayersMutation();
  const [writeIn, writingIn] = useWriteInFriendMutation();

  const { isCaptain } = match.me;
  const isLoading = invitation.isLoading || writingIn.isLoading;
  const freeSeats = match.capacity - match.takenSeats;

  const day = bakuDay(match.startsAt);
  const time = `${t(`shortDays.${dayName(day)}`)}, ${formatDay(day)} · ${bakuTime(match.startsAt)}`;

  function getState(playerId: string): Membership | undefined {
    if (match.players.some((player) => player.id === playerId)) return "Member";
    // A player who was written in could have left since then.
    return states[playerId] === "Member" ? undefined : states[playerId];
  }

  function toggle(playerId: string) {
    setSelected(
      selected.includes(playerId)
        ? selected.filter((id) => id !== playerId)
        : [...selected, playerId],
    );
  }

  async function invite(form: { playerIds: string[] } | { teamId: string }) {
    setFailed({});
    const { data } = await invitePlayers({ matchId: match.id, ...form });
    if (!data) return;
    setStates({
      ...states,
      ...Object.fromEntries(data.map((player) => [player.id, player.membership])),
    });
    if ("teamId" in form) setInvitedTeams([...invitedTeams, form.teamId]);
    else setSelected([]);
  }

  // One by one: every friend has their own limits and can be refused.
  async function writeInSelected() {
    invitation.reset();
    const errors: Record<string, RequestError> = {};
    for (const playerId of selected) {
      const { error } = await writeIn({ matchId: match.id, playerId });
      if (error) errors[playerId] = error;
    }
    setFailed(errors);
    setSelected([]);
  }

  return (
    <Screen
      footer={
        isCaptain && freeSeats > 0 ? (
          <>
            <ErrorText error={invitation.error} />
            <Button
              title={
                selected.length > 0
                  ? `${t("invite.send")} · ${selected.length}`
                  : t("invite.chooseFriends")
              }
              disabled={selected.length === 0 || isLoading}
              onPress={() => invite({ playerIds: selected })}
            />
            {selected.length > 0 && (
              <Button
                variant="text"
                title={t("invite.writeIn")}
                disabled={selected.length > freeSeats || isLoading}
                onPress={writeInSelected}
              />
            )}
          </>
        ) : undefined
      }
    >
      <ScreenHeader
        title={t("invite.title")}
        subtitle={`${time} · ${freeSeats > 0 ? t("lobby.freeSeats", { value: freeSeats }) : t("lobby.gathered")}`}
      />
      <View className="gap-3">
        <InviteLinkCard
          matchId={match.id}
          place={`${time}, ${match.field.complexName} · ${match.field.name}`}
        />
        {isCaptain && (
          <>
            <Teams
              userId={userId}
              invited={invitedTeams}
              disabled={isLoading || freeSeats === 0}
              onInvite={(teamId) => invite({ teamId })}
            />
            <Friends
              userId={userId}
              selected={selected}
              failed={failed}
              disabled={isLoading || freeSeats === 0}
              getState={getState}
              onToggle={toggle}
            />
          </>
        )}
      </View>
    </Screen>
  );
}

interface TeamsProps {
  userId: string;
  invited: string[];
  disabled: boolean;
  onInvite: (teamId: string) => void;
}

function Teams({ userId, invited, disabled, onInvite }: TeamsProps) {
  const { t } = useTranslation();
  const { data } = useGetMyTeamsQuery(userId, { refetchOnMountOrArgChange: 30 });

  // Only the captain of a team and the deputies can invite all of it.
  const teams = data?.teams.filter((team) => team.role !== "Player" && team.memberCount > 1) ?? [];
  if (teams.length === 0) return null;

  return (
    <>
      <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
        {t("invite.team")}
      </Text>
      <View className="rounded-2xl border border-border bg-surface px-4 py-1">
        {teams.map((team, index) => (
          <View
            key={team.id}
            className={`flex-row items-center gap-3 py-2.5 ${index < teams.length - 1 ? "border-b border-surface-muted" : ""}`}
          >
            <View className="h-11 w-11 items-center justify-center rounded-full bg-ink">
              <Icon name="team" size={24} color="#b8e94a" />
            </View>
            <View className="flex-1">
              <Text className="font-body-bold text-base text-ink">{team.name}</Text>
              <Text className="font-body text-sm text-text-secondary">
                {t("newMatch.players", { value: team.memberCount })}
              </Text>
            </View>
            {invited.includes(team.id) ? (
              <Badge title={t("invite.states.Invited")} />
            ) : (
              <Pressable
                accessibilityRole="button"
                accessibilityLabel={t("invite.inviteTeam", { name: team.name })}
                hitSlop={4}
                disabled={disabled}
                onPress={() => onInvite(team.id)}
                className="h-9 justify-center rounded-[10px] bg-brand px-4 active:opacity-80 disabled:opacity-50"
              >
                <Text className="font-body-bold text-sm text-white">{t("invite.all")}</Text>
              </Pressable>
            )}
          </View>
        ))}
      </View>
    </>
  );
}

interface FriendsProps {
  userId: string;
  selected: string[];
  failed: Record<string, RequestError>;
  disabled: boolean;
  getState: (playerId: string) => Membership | undefined;
  onToggle: (playerId: string) => void;
}

function Friends({ userId, selected, failed, disabled, getState, onToggle }: FriendsProps) {
  const { t } = useTranslation();
  const friends = useGetFriendsInfiniteQuery({ userId }, { refetchOnMountOrArgChange: 30 });
  const items = friends.data?.pages.flatMap((page) => page.items) ?? [];

  return (
    <>
      <View className="flex-row items-baseline justify-between">
        <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
          {t("invite.friends")}
        </Text>
        {selected.length > 0 && (
          <Text className="font-body text-sm text-text-secondary">
            {t("invite.selected", { value: selected.length })}
          </Text>
        )}
      </View>

      {items.length > 0 && (
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          {items.map((friend, index) => {
            const state = getState(friend.id);
            const isSelected = selected.includes(friend.id);
            // An invited friend can still be written in, for example after a phone call.
            const isDisabled = disabled || state === "Member" || state === "RequestSent";
            return (
              <Pressable
                key={friend.id}
                accessibilityRole="checkbox"
                accessibilityLabel={friend.name}
                accessibilityState={{ checked: isSelected, disabled: isDisabled }}
                disabled={isDisabled}
                onPress={() => onToggle(friend.id)}
                className={index < items.length - 1 ? "border-b border-surface-muted" : ""}
              >
                <PlayerRow player={friend}>
                  {state && <Badge title={t(`invite.states.${state}`)} />}
                  {(!state || state === "Invited") && (
                    <View
                      className={`h-[22px] w-[22px] items-center justify-center rounded ${isSelected ? "bg-brand" : "border border-input-strong"}`}
                    >
                      {isSelected && <Icon name="check" size={18} color="#ffffff" />}
                    </View>
                  )}
                </PlayerRow>
                {state !== "Member" && failed[friend.id] && (
                  <View className="pb-2.5">
                    <ErrorText error={failed[friend.id]} />
                  </View>
                )}
              </Pressable>
            );
          })}
        </View>
      )}

      {friends.isSuccess && items.length === 0 && (
        <Text className="font-body text-sm text-text-secondary">{t("invite.noFriends")}</Text>
      )}
      {friends.isError ? (
        <View className="gap-3">
          <ErrorText error={friends.error} />
          <Button title={t("common.retry")} onPress={friends.refetch} />
        </View>
      ) : friends.isLoading || friends.isFetchingNextPage ? (
        <ActivityIndicator color="#187a41" className="py-3" />
      ) : (
        friends.hasNextPage && (
          <Button
            variant="text"
            title={t("invite.moreFriends")}
            onPress={() => friends.fetchNextPage()}
          />
        )
      )}
    </>
  );
}

function Badge({ title }: { title: string }) {
  return (
    <View className="h-[26px] justify-center rounded-lg bg-brand-soft px-2.5">
      <Text className="font-body-bold text-xs text-brand-pressed">{title}</Text>
    </View>
  );
}
