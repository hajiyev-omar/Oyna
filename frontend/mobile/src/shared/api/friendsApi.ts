import { baseApi } from "./baseApi";
import type { ProfileForm } from "./profileApi";

export interface Friend extends ProfileForm {
  id: string;
  // null while the player is new
  rating: number | null;
}

interface FriendPage {
  items: Friend[];
  nextCursor: string | null;
  // All that match, not only this page
  total: number;
}

type Friendship = "None" | "RequestSent" | "RequestReceived" | "Friends" | "Self";

export interface PlayerCard extends Friend {
  // The year of the first sign-in
  playsSince: number;
  friendship: Friendship;
}

export const friendsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see these friends.
    getFriends: build.infiniteQuery<
      FriendPage,
      { userId: string; search?: string },
      string | undefined
    >({
      query: ({ queryArg: { search }, pageParam }) => ({
        url: "/friends",
        params: { search, cursor: pageParam, pageSize: 50 },
      }),
      infiniteQueryOptions: {
        initialPageParam: undefined,
        getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
      },
      providesTags: ["Friends"],
    }),

    // Newest first
    getFriendRequests: build.query<FriendPage, string>({
      query: () => ({ url: "/friends/requests", params: { pageSize: 100 } }),
      providesTags: ["Friends"],
    }),

    getPlayer: build.query<PlayerCard, { id: string; userId: string }>({
      query: ({ id }) => `/players/${id}`,
      providesTags: ["Friends"],
    }),

    // The first 20 by name
    searchPlayers: build.query<PlayerCard[], { search: string; userId: string }>({
      query: ({ search }) => ({ url: "/players", params: { search } }),
      providesTags: ["Friends"],
    }),

    // Two players who ask each other become friends at once.
    askFriend: build.mutation<{ friendship: Friendship }, string>({
      query: (id) => ({ url: `/friends/${id}/request`, method: "POST" }),
      // The profile has the numbers of friends and requests.
      invalidatesTags: ["Friends", "Profile"],
    }),

    answerFriend: build.mutation<null, { id: string; answer: "accept" | "decline" }>({
      query: ({ id, answer }) => ({ url: `/friends/${id}/${answer}`, method: "POST" }),
      invalidatesTags: ["Friends", "Profile"],
    }),

    removeFriend: build.mutation<null, string>({
      query: (id) => ({ url: `/friends/${id}`, method: "DELETE" }),
      invalidatesTags: ["Friends", "Profile"],
    }),
  }),
});

export const {
  useGetFriendsInfiniteQuery,
  useGetFriendRequestsQuery,
  useGetPlayerQuery,
  useSearchPlayersQuery,
  useAskFriendMutation,
  useAnswerFriendMutation,
  useRemoveFriendMutation,
} = friendsApi;
