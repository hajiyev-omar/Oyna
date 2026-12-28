import { baseApi } from "./baseApi";
import type { UserAction, UserCard, UserFilter, UserList } from "./types";

const url = "/admin/users";

export const usersApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getUsers: build.query<UserList, UserFilter>({
      query: (params) => ({ url, params }),
      providesTags: ["Users"],
    }),

    getUser: build.query<UserCard, string>({
      query: (id) => ({ url: `${url}/${id}` }),
      providesTags: ["Users"],
    }),

    // All actions work the same way: a name in the address and a reason in the body.
    userAction: build.mutation<void, UserAction>({
      query: ({ id, action, ...data }) => ({
        url: `${url}/${id}/${action}`,
        method: "POST",
        data,
      }),
      invalidatesTags: ["Users"],
    }),
  }),
});

export const { useGetUsersQuery, useGetUserQuery, useUserActionMutation } = usersApi;
