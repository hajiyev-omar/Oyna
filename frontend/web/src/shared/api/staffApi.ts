import { baseApi } from "./baseApi";
import type { NewStaffMember, OwnerComplex, StaffMember } from "./types";

const url = "/owner/staff";

export const staffApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getMyComplexes: build.query<OwnerComplex[], void>({
      query: () => ({ url: "/owner/complexes" }),
      transformResponse: (data: { items: OwnerComplex[] }) => data.items,
      providesTags: ["Complexes"],
    }),

    getStaff: build.query<StaffMember[], void>({
      query: () => ({ url }),
      transformResponse: (data: { items: StaffMember[] }) => data.items,
      providesTags: ["Staff"],
    }),

    addStaff: build.mutation<StaffMember, NewStaffMember>({
      query: (data) => ({ url, method: "POST", data }),
      invalidatesTags: ["Staff"],
    }),

    removeStaff: build.mutation<void, string>({
      query: (id) => ({ url: `${url}/${id}`, method: "DELETE" }),
      invalidatesTags: ["Staff"],
    }),
  }),
});

export const {
  useGetMyComplexesQuery,
  useGetStaffQuery,
  useAddStaffMutation,
  useRemoveStaffMutation,
} = staffApi;
