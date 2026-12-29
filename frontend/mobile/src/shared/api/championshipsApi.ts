import { baseApi } from "./baseApi";
import type { TeamForm, TeamMember } from "./teamsApi";

type ChampionshipStatus = "Registration" | "Closed" | "Running" | "Finished" | "Cancelled";

export interface TeamName {
  id: string;
  name: string;
}

export interface ChampionshipCard {
  id: string;
  name: { az: string; ru: string; en: string };
  status: ChampionshipStatus;
  format: TeamForm["format"];
  system: "GroupsPlayOff" | "PlayOff" | "League";
  // Days in Baku: "2026-12-28"
  startsOn: string;
  endsOn: string;
  registrationUntil: string;
  // Teams can apply now
  isOpen: boolean;
  isFull: boolean;
  // Approved teams
  teams: number;
  places: number;
  prizesMinor: { first: number | null; second: number | null; third: number | null };
  // null until the championship is finished
  winner: TeamName | null;
  second: TeamName | null;
  third: TeamName | null;
}

export interface Requirement {
  code: "FreePlayers" | "RosterSize" | "TeamRating" | "CorporateTeam";
  isMet: boolean;
  needed: number | null;
  // null for the rating of a new team
  current: number | null;
}

interface Application {
  id: string;
  status: "Waiting" | "Approved" | "Rejected" | "Withdrawn";
  rejectReason: string | null;
}

export interface Championship extends ChampionshipCard {
  plannedGroups: number | null;
  squadSize: number;
  entryFeeMinor: number | null;
  complexes: { id: string; name: string }[];
  cancelReason: string | null;
  // null until the groups are formed. The games have everything from it.
  draw: object | null;
  // Teams of which the caller is the captain
  myTeams: TeamName[];
  // One of them, null when there is none
  team:
    | (TeamName & {
        requirements: Requirement[];
        // null when the captain can apply now
        cannotApply: "RegistrationClosed" | "AlreadyApplied" | "Full" | "RequirementsNotMet" | null;
        application: Application | null;
      })
    | null;
}

export interface SquadPlayer extends Omit<TeamMember, "role"> {
  // In the squad of another team here
  isTaken: boolean;
}

export interface Game {
  id: string;
  number: number;
  stage:
    "Group" | "RoundOf32" | "RoundOf16" | "QuarterFinal" | "SemiFinal" | "ThirdPlace" | "Final";
  // Only in a group
  group: string | null;
  round: number | null;
  // null while the team is not known
  teamA: TeamName | null;
  teamB: TeamName | null;
  // Where the team comes from: "A1" is the first of group A, "W13" is the winner of game 13.
  fromA: string | null;
  fromB: string | null;
  slot: { fieldName: string; complexName: string; startsAt: string } | null;
  isLive: boolean;
  result: {
    kind: "Played" | "Technical";
    scoreA: number;
    scoreB: number;
    penaltiesA: number | null;
    penaltiesB: number | null;
    winnerTeamId: string | null;
  } | null;
}

export interface GroupRow {
  place: number;
  team: TeamName;
  played: number;
  wins: number;
  draws: number;
  losses: number;
  goalsFor: number;
  goalsAgainst: number;
  points: number;
}

export interface Scorer {
  playerId: string;
  name: string;
  team: TeamName;
  goals: number;
}

// Everything is empty until the groups are formed.
export interface Games {
  groups: { name: string; rows: GroupRow[] }[];
  games: Game[];
  // Most goals first
  scorers: Scorer[];
  myNextGame: { gameId: string; teamId: string } | null;
}

interface ListFilter {
  // Only for the cache: every captain has their own teams.
  userId: string;
  tab: "Active" | "Past";
  // "Suitable": a team of mine can apply now
  filter: "All" | "Suitable";
}

export const championshipsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    getChampionships: build.infiniteQuery<
      { items: ChampionshipCard[]; nextCursor: string | null },
      ListFilter,
      string | undefined
    >({
      query: ({ queryArg: { tab, filter }, pageParam }) => ({
        url: "/championships",
        params: { tab, filter, cursor: pageParam },
      }),
      infiniteQueryOptions: {
        initialPageParam: undefined,
        getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
      },
      providesTags: ["Championships"],
    }),

    // Without a team the server chooses one of mine.
    getChampionship: build.query<Championship, { id: string; userId: string; teamId?: string }>({
      query: ({ id, teamId }) => ({ url: `/championships/${id}`, params: { teamId } }),
      providesTags: ["Championships"],
    }),

    getChampionshipGames: build.query<Games, { id: string; userId: string }>({
      query: ({ id }) => `/championships/${id}/games`,
    }),

    getSquadPlayers: build.query<
      { squadSize: number; players: SquadPlayer[] },
      { id: string; teamId: string }
    >({
      query: ({ id, teamId }) => `/championships/${id}/teams/${teamId}/players`,
      providesTags: ["Championships"],
    }),

    // After a refusal the players and the places are loaded again too.
    applyToChampionship: build.mutation<
      Application,
      { id: string; requestId: string; teamId: string; playerIds: string[] }
    >({
      query: ({ id, ...body }) => ({
        url: `/championships/${id}/applications`,
        method: "POST",
        body,
      }),
      invalidatesTags: ["Championships"],
    }),

    withdrawApplication: build.mutation<null, { id: string; applicationId: string }>({
      query: ({ id, applicationId }) => ({
        url: `/championships/${id}/applications/${applicationId}/withdraw`,
        method: "POST",
      }),
      invalidatesTags: ["Championships"],
    }),
  }),
});

export const {
  useGetChampionshipsInfiniteQuery,
  useGetChampionshipQuery,
  useGetChampionshipGamesQuery,
  useGetSquadPlayersQuery,
  useApplyToChampionshipMutation,
  useWithdrawApplicationMutation,
} = championshipsApi;
