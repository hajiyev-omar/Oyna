import { useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, Pressable, Text, View } from "react-native";
import {
  useGetFriendsInfiniteQuery,
  useSearchPlayersQuery,
  type Friend,
} from "@/shared/api/friendsApi";
import {
  useGetTeamQuery,
  useInviteToTeamMutation,
  type Team,
  type TeamMembership,
} from "@/shared/api/teamsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PlayerLink } from "@/shared/friends/PlayerLink";
import { useDebounced } from "@/shared/lib/useDebounced";
import { Button } from "@/shared/ui/Button";
import { LoadState } from "@/shared/ui/LoadState";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { SearchInput } from "@/shared/ui/SearchInput";

export default function InviteToTeamScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const {
    data: team,
    error,
    refetch,
  } = useGetTeamQuery({ id, userId: user?.id ?? "" }, { skip: !user });

  if (!team || !user) return <LoadState error={error} onRetry={refetch} />;
  return <Invite team={team} userId={user.id} />;
}

// Friends first. With a name in the search: all players.
function Invite({ team, userId }: { team: Team; userId: string }) {
  const { t } = useTranslation();
  const [text, setText] = useState("");
  const search = useDebounced(text.trim());
  const isSearch = search.length > 1;
  // What the server said about the players who were invited here.
  const [states, setStates] = useState<Record<string, TeamMembership>>({});

  const friends = useGetFriendsInfiniteQuery({ userId }, { refetchOnMountOrArgChange: 30 });
  const found = useSearchPlayersQuery({ search, userId }, { skip: !isSearch });
  const players: Friend[] | undefined = isSearch
    ? found.currentData
    : friends.data?.pages.flatMap((page) => page.items);
  const { error, refetch } = isSearch ? found : friends;

  return (
    <Screen>
      <ScreenHeader
        title={t("teams.invite")}
        subtitle={`${team.name} · ${t("teams.places", { taken: team.memberCount, max: team.maxMembers })}`}
      />
      <View className="gap-3">
        <SearchInput
          placeholder={t("friends.playerName")}
          maxLength={40}
          value={text}
          onChange={setText}
        />
        {!isSearch && (
          <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
            {t("friends.title")}
          </Text>
        )}
        {players && players.length > 0 && (
          <View className="rounded-2xl border border-border bg-surface px-4 py-1">
            {players.map((player, index) => (
              <View
                key={player.id}
                className={index < players.length - 1 ? "border-b border-surface-muted" : ""}
              >
                <PlayerToInvite
                  teamId={team.id}
                  player={player}
                  state={
                    team.members.some((member) => member.id === player.id)
                      ? "Member"
                      : states[player.id]
                  }
                  onInvited={(state) => setStates((old) => ({ ...old, [player.id]: state }))}
                />
              </View>
            ))}
          </View>
        )}
        {players?.length === 0 && (
          <Text className="font-body text-base text-text-secondary">
            {t(isSearch ? "friends.notFound" : "teams.noFriends")}
          </Text>
        )}
        {error ? (
          <>
            <ErrorText error={error} />
            <Button title={t("common.retry")} onPress={refetch} />
          </>
        ) : !players || (!isSearch && friends.isFetchingNextPage) ? (
          <ActivityIndicator color="#187a41" className="py-6" />
        ) : (
          !isSearch &&
          friends.hasNextPage && (
            <Button
              variant="text"
              title={t("invite.moreFriends")}
              onPress={() => friends.fetchNextPage()}
            />
          )
        )}
      </View>
    </Screen>
  );
}

interface PlayerToInviteProps {
  teamId: string;
  player: Friend;
  state?: TeamMembership;
  onInvited: (state: TeamMembership) => void;
}

function PlayerToInvite({ teamId, player, state, onInvited }: PlayerToInviteProps) {
  const { t } = useTranslation();
  const [invitePlayer, { isLoading, error }] = useInviteToTeamMutation();

  async function invite() {
    const { data } = await invitePlayer({ teamId, playerId: player.id });
    if (data) onInvited(data.membership);
  }

  return (
    <>
      <PlayerLink player={player}>
        {state === "Member" || state === "Invited" ? (
          <View className="h-[26px] justify-center rounded-lg bg-brand-soft px-2.5">
            <Text className="font-body-bold text-xs text-brand-pressed">
              {t(`teams.states.${state}`)}
            </Text>
          </View>
        ) : (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={`${t("teams.inviteOne")}: ${player.name}`}
            disabled={isLoading}
            onPress={invite}
            className="h-11 justify-center rounded-xl bg-brand px-3 active:opacity-80 disabled:opacity-50"
          >
            <Text className="font-body-bold text-sm text-white">{t("teams.inviteOne")}</Text>
          </Pressable>
        )}
      </PlayerLink>
      {error && (
        <View className="pb-2.5">
          <ErrorText error={error} />
        </View>
      )}
    </>
  );
}
