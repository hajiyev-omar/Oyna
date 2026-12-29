import { uuid } from "expo";
import { baseApi } from "./baseApi";
import type { FieldFormat } from "./fieldsApi";
import type { ProfileForm } from "./profileApi";

export interface MatchCard {
  id: string;
  startsAt: string;
  field: {
    id: string;
    name: string;
    complexName: string;
    format: FieldFormat;
    indoor: boolean;
    latitude: number;
    longitude: number;
    district: string;
  };
}

export interface MyMatchCard extends MatchCard {
  capacity: number;
  takenSeats: number;
  entryOpensAt: string;
}

// Soonest first in every list.
export interface MyMatches {
  // Also a match that is being played now.
  upcoming: MyMatchCard[];
  requests: MyMatchCard[];
  invitations: (MyMatchCard & { invitedBy: string })[];
  serverTime: string;
}

export interface PastMatchCard extends MatchCard {
  // null for a cancelled match
  result: {
    status: "AwaitingScores" | "OneSubmitted" | "Disputed" | "Accepted" | "Final";
    source: "Agreed" | "Timeout" | "Admin" | "NoResult" | null;
    // null until the score is accepted, and when there is no result
    scoreA: number | null;
    scoreB: number | null;
    outcome: "Win" | "Draw" | "Loss" | null;
    // null before the final result, for a new player and when the rating did not change
    ratingChange: number | null;
  } | null;
  // What the match waits for from this player
  actionNeeded: "SendScore" | "WriteStatement" | "AnswerQuestion" | null;
}

interface PastMatchPage {
  items: PastMatchCard[];
  nextCursor: string | null;
}

// Who can join. The rating and the position are only for open matches.
export interface Conditions {
  access: "Closed" | "Open" | "OpenByRequest";
  ratingMin: number | null;
  ratingMax: number | null;
  neededPosition: ProfileForm["position"] | null;
}

export interface MatchPlayer {
  id: string;
  name: string;
  position: ProfileForm["position"];
  // null while the player is new
  rating: number | null;
  seatNo: number;
  isCaptain: boolean;
  // The captain wrote this friend in.
  isWrittenIn: boolean;
}

interface Side {
  // null only when nobody is left on the side
  captainId: string | null;
  playerIds: string[];
}

// Two teams for the game. The captain of the match is on side A.
interface Split {
  sideA: Side;
  sideB: Side;
}

// The match as this player sees it.
export interface Match extends MatchCard, Conditions {
  status: "Active" | "Finished" | "Cancelled";
  cancelReason: "ByCaptain" | "NotGathered" | "ByOwner" | "ByAdmin" | "HoldExpired" | null;
  capacity: number;
  takenSeats: number;
  gathering: { deadline: string; isOver: boolean };
  // null until the captain confirms the sides, and for players from outside
  split: Split | null;
  entryOpensAt: string;
  // Later than this, leaving costs rating when nobody takes the place.
  freeLeaveUntil: string;
  players: MatchPlayer[];
  priceMinor: number;
  me: {
    isCaptain: boolean;
    // False when the match is full and it is too late.
    canCancel: boolean;
    // Open requests, null for everyone except the captain.
    requestCount: number | null;
    // RequestClosed: the match became full before the captain answered.
    membership: "None" | "RequestSent" | "RequestClosed" | "Invited" | "Member";
    // Always true for a new player.
    ratingFits: boolean;
    // Only a hint, it does not stop anyone.
    positionFits: boolean;
  };
  serverTime: string;
}

export interface OpenMatch extends MatchCard, Conditions {
  // null without a location
  distanceMeters: number | null;
  capacity: number;
  takenSeats: number;
  priceMinor: number;
  // Only the first three
  players: { id: string; name: string }[];
}

interface OpenMatchPage {
  items: OpenMatch[];
  nextCursor: string | null;
}

interface OpenMatchFilters {
  // Only for the cache: a player does not see the matches they are in.
  userId: string;
  date?: string;
  myLevel?: boolean;
  position?: ProfileForm["position"];
  format?: FieldFormat;
  latitude?: number;
  longitude?: number;
  maxKm?: number;
}

// What a player sees before joining by a code.
export interface Invite extends MatchCard {
  captainName: string;
  status: Match["status"];
  capacity: number;
  takenSeats: number;
}

export interface InvitedPlayer {
  id: string;
  // RequestSent: the player had asked for a place before.
  membership: "Invited" | "RequestSent" | "Member";
}

// A player who asks the captain for a place.
export type JoinRequest = Pick<MatchPlayer, "id" | "name" | "position" | "rating">;

interface JoinRequests {
  // Oldest first
  items: JoinRequest[];
  freeSeats: number;
}

interface InviteLink {
  code: string;
  url: string;
}

interface NewMatch extends Conditions {
  requestId: string;
  bookingId: string;
}

export const matchesApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see old matches.
    getMyMatches: build.query<MyMatches, string>({
      query: () => "/matches/mine",
      providesTags: ["Matches"],
    }),

    getPastMatches: build.infiniteQuery<PastMatchPage, string, string | undefined>({
      query: ({ pageParam }) => ({ url: "/matches/mine/past", params: { cursor: pageParam } }),
      infiniteQueryOptions: {
        initialPageParam: undefined,
        getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
      },
      providesTags: ["Matches"],
    }),

    getOpenMatches: build.infiniteQuery<OpenMatchPage, OpenMatchFilters, string | undefined>({
      query: ({ queryArg: { userId: _, ...filters }, pageParam }) => ({
        url: "/matches",
        params: { ...filters, cursor: pageParam },
      }),
      infiniteQueryOptions: {
        initialPageParam: undefined,
        getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
      },
      providesTags: ["Matches"],
    }),

    getInvite: build.query<Invite, string>({
      query: (code) => `/match-invites/${code}`,
    }),

    joinByInvite: build.mutation<{ matchId: string }, { code: string; requestId: string }>({
      query: ({ code, requestId }) => ({
        url: `/match-invites/${code}/join`,
        method: "POST",
        body: { requestId },
      }),
      invalidatesTags: ["Matches"],
    }),

    getMatch: build.query<Match, { id: string; userId: string }>({
      query: ({ id }) => `/matches/${id}`,
      providesTags: ["Matches"],
    }),

    changeConditions: build.mutation<Match, Conditions & { id: string }>({
      query: ({ id, ...body }) => ({ url: `/matches/${id}/conditions`, method: "PUT", body }),
      invalidatesTags: ["Matches"],
    }),

    removePlayer: build.mutation<null, { matchId: string; playerId: string }>({
      query: ({ matchId, playerId }) => ({
        url: `/matches/${matchId}/seats/${playerId}`,
        method: "DELETE",
      }),
      invalidatesTags: ["Matches"],
    }),

    // Takes a place, or asks the captain for one.
    joinMatch: build.mutation<null, { matchId: string; requestId: string }>({
      query: ({ matchId, requestId }) => ({
        url: `/matches/${matchId}/join`,
        method: "POST",
        body: { requestId },
      }),
      // Also after an error: it often means that the match has changed.
      invalidatesTags: ["Matches"],
    }),

    leaveMatch: build.mutation<null, string>({
      query: (matchId) => ({ url: `/matches/${matchId}/leave`, method: "POST" }),
      invalidatesTags: ["Matches"],
    }),

    handOver: build.mutation<null, { matchId: string; playerId: string; leave: boolean }>({
      query: ({ matchId, ...body }) => ({
        url: `/matches/${matchId}/captain`,
        method: "PUT",
        body,
      }),
      invalidatesTags: ["Matches"],
    }),

    cancelMatch: build.mutation<null, string>({
      query: (matchId) => ({ url: `/matches/${matchId}/cancel`, method: "POST" }),
      // The hour of the field is free again.
      invalidatesTags: ["Matches", "Hours"],
    }),

    declineInvitation: build.mutation<null, string>({
      query: (matchId) => ({ url: `/matches/${matchId}/invitation/decline`, method: "POST" }),
      invalidatesTags: ["Matches"],
    }),

    withdrawRequest: build.mutation<null, string>({
      query: (matchId) => ({ url: `/matches/${matchId}/requests/mine`, method: "DELETE" }),
      invalidatesTags: ["Matches"],
    }),

    getRequests: build.query<JoinRequests, string>({
      query: (matchId) => `/matches/${matchId}/requests`,
      providesTags: ["Matches"],
    }),

    answerRequest: build.mutation<
      null,
      { matchId: string; playerId: string; answer: "accept" | "decline" }
    >({
      query: ({ matchId, playerId, answer }) => ({
        url: `/matches/${matchId}/requests/${playerId}/${answer}`,
        method: "POST",
      }),
      // Also after an error: the player may have taken the request back.
      invalidatesTags: ["Matches"],
    }),

    // Nothing is saved, and every answer may be different.
    suggestSplit: build.mutation<Split, string>({
      query: (matchId) => ({ url: `/matches/${matchId}/split/suggestion`, method: "POST" }),
    }),

    confirmSplit: build.mutation<
      Match,
      { matchId: string; sideA: string[]; sideB: string[]; captainB: string }
    >({
      query: ({ matchId, ...body }) => ({ url: `/matches/${matchId}/split`, method: "PUT", body }),
      // Also after an error: somebody may have joined or left.
      invalidatesTags: ["Matches"],
    }),

    getInviteLink: build.query<InviteLink, string>({
      query: (matchId) => `/matches/${matchId}/invite-link`,
    }),

    invitePlayers: build.mutation<
      InvitedPlayer[],
      { matchId: string } & ({ playerIds: string[] } | { teamId: string })
    >({
      query: ({ matchId, ...body }) => ({
        url: `/matches/${matchId}/invitations`,
        method: "POST",
        body,
      }),
      transformResponse: ({ players }: { players: InvitedPlayer[] }) => players,
      invalidatesTags: ["Matches"],
    }),

    // Gives a friend a place without asking them. A repeat is safe: nobody gets two places.
    writeInFriend: build.mutation<null, { matchId: string; playerId: string }>({
      query: ({ matchId, playerId }) => ({
        url: `/matches/${matchId}/seats`,
        method: "POST",
        body: { requestId: uuid.v4(), playerId },
      }),
      invalidatesTags: ["Matches"],
    }),

    createMatch: build.mutation<Match, NewMatch>({
      query: (body) => ({ url: "/matches", method: "POST", body }),
      // Also after an error: the match may be there and only the answer was lost.
      invalidatesTags: ["Matches", "Hours"],
    }),
  }),
});

export const {
  useGetMyMatchesQuery,
  useGetOpenMatchesInfiniteQuery,
  useGetInviteQuery,
  useJoinByInviteMutation,
  useGetMatchQuery,
  useChangeConditionsMutation,
  useRemovePlayerMutation,
  useJoinMatchMutation,
  useLeaveMatchMutation,
  useHandOverMutation,
  useCancelMatchMutation,
  useDeclineInvitationMutation,
  useWithdrawRequestMutation,
  useGetPastMatchesInfiniteQuery,
  useGetRequestsQuery,
  useAnswerRequestMutation,
  useSuggestSplitMutation,
  useConfirmSplitMutation,
  useGetInviteLinkQuery,
  useInvitePlayersMutation,
  useWriteInFriendMutation,
  useCreateMatchMutation,
} = matchesApi;
