import { baseApi } from "./baseApi";
import { fieldRequestsMock } from "./mocks/fieldRequestsMock";
import type { FieldRequest, FieldRequestDecision } from "./types";

// temporary: all three work on the mock until the backend is ready
export const fieldRequestsApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    getFieldRequests: build.query<FieldRequest[], void>({
      queryFn: () => ({ data: fieldRequestsMock.items }),
      providesTags: ["FieldRequests"],
    }),

    getFieldRequest: build.query<FieldRequest, string>({
      queryFn: (id) => {
        const request = fieldRequestsMock.items.find((r) => r.id === id);
        return request ? { data: request } : { error: { status: 404 } };
      },
      providesTags: ["FieldRequests"],
    }),

    decideFieldRequest: build.mutation<null, FieldRequestDecision>({
      queryFn: ({ id, status }) => {
        fieldRequestsMock.items = fieldRequestsMock.items.map((r) =>
          r.id === id ? { ...r, status } : r,
        );
        return { data: null };
      },
      invalidatesTags: ["FieldRequests"],
    }),
  }),
});

export const {
  useGetFieldRequestsQuery,
  useGetFieldRequestQuery,
  useDecideFieldRequestMutation,
} = fieldRequestsApi;
