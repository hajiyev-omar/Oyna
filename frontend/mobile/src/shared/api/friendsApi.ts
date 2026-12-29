import { baseApi } from "./baseApi";
import type { ProfileForm } from "./profileApi";

export interface Friend {
  id: string;
  name: string;
  position: ProfileForm["position"];
  // null while the player is new
  rating: number | null;
}

interface FriendPage {
  items: Friend[];
  nextCursor: string | null;
}

export const friendsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see these friends.
    getFriends: build.infiniteQuery<FriendPage, string, string | undefined>({
      query: ({ pageParam }) => ({ url: "/friends", params: { cursor: pageParam, pageSize: 50 } }),
      infiniteQueryOptions: {
        initialPageParam: undefined,
        getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
      },
    }),
  }),
});

export const { useGetFriendsInfiniteQuery } = friendsApi;
