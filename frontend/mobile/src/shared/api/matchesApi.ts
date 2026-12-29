import { uuid } from "expo";
import { baseApi } from "./baseApi";
import type { ProfileForm } from "./profileApi";

export interface MatchCard {
  id: string;
  startsAt: string;
  field: { id: string; name: string; complexName: string };
}

interface MyMatches {
  // Soonest first, also a match that is being played now.
  upcoming: MatchCard[];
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

// The match as this player sees it.
export interface Match extends MatchCard, Conditions {
  status: "Active" | "Finished" | "Cancelled";
  cancelReason: "ByCaptain" | "NotGathered" | "ByOwner" | "ByAdmin" | "HoldExpired" | null;
  capacity: number;
  takenSeats: number;
  gathering: { deadline: string };
  entryOpensAt: string;
  players: MatchPlayer[];
  me: { isCaptain: boolean };
  serverTime: string;
}

export interface InvitedPlayer {
  id: string;
  // RequestSent: the player had asked for a place before.
  membership: "Invited" | "RequestSent" | "Member";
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
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see old matches.
    getMyMatches: build.query<MyMatches, string>({
      query: () => "/matches/mine",
      providesTags: ["Matches"],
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
  useGetMatchQuery,
  useChangeConditionsMutation,
  useRemovePlayerMutation,
  useGetInviteLinkQuery,
  useInvitePlayersMutation,
  useWriteInFriendMutation,
  useCreateMatchMutation,
} = matchesApi;
