import { API_URL } from "@/shared/lib/apiUrl";
import { baseApi } from "./baseApi";

export type FieldFormat = "5x5" | "6x6" | "7x7" | "8x8" | "11x11";

export interface HourSlot {
  startsAt: string;
  time: string;
  priceMinor: number;
  status: "Free" | "Taken";
}

export interface FoundField {
  id: string;
  name: string;
  complex: { id: string; name: string; address: string; district: string };
  format: FieldFormat;
  indoor: boolean;
  priceFromMinor: number;
  priceToMinor: number;
  photoIds: string[];
  // null without a location
  distanceMeters: number | null;
  // null without a date
  hours: HourSlot[] | null;
}

interface FieldPage {
  items: FoundField[];
  page: number;
  pageSize: number;
  total: number;
}

export interface FieldFilters {
  search?: string;
  date?: string;
  format?: FieldFormat;
  indoor?: boolean;
  latitude?: number;
  longitude?: number;
}

export const fieldPhotoUrl = (photoId: string) => `${API_URL}/api/v1/fields/photos/${photoId}`;

export const fieldsApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    findFields: build.infiniteQuery<FieldPage, FieldFilters, number>({
      query: ({ queryArg, pageParam }) => ({
        url: "/fields",
        params: { ...queryArg, page: pageParam },
      }),
      infiniteQueryOptions: {
        initialPageParam: 1,
        getNextPageParam: ({ page, pageSize, total }) =>
          page * pageSize < total ? page + 1 : undefined,
      },
    }),
  }),
});

export const { useFindFieldsInfiniteQuery } = fieldsApi;
