import { API_URL } from "@/shared/lib/apiUrl";
import { baseApi } from "./baseApi";

export const formats = ["5x5", "6x6", "7x7", "8x8", "11x11"] as const;
export const amenities = [
  "Shower",
  "Parking",
  "Lighting",
  "ChangingRoom",
  "Cafe",
  "Stands",
] as const;

export type FieldFormat = (typeof formats)[number];
export type Amenity = (typeof amenities)[number];

export interface HourSlot {
  startsAt: string;
  time: string;
  priceMinor: number;
  status: "Free" | "Taken";
}

export interface Field {
  id: string;
  name: string;
  complex: {
    id: string;
    name: string;
    address: string;
    district: string;
    amenities: Amenity[];
  };
  format: FieldFormat;
  surface: "ArtificialGrass" | "NaturalGrass" | "Parquet" | "Rubber";
  indoor: boolean;
  priceFromMinor: number;
  priceToMinor: number;
  photoIds: string[];
}

export interface FoundField extends Field {
  // null without a location
  distanceMeters: number | null;
  // null without a date
  hours: HourSlot[] | null;
}

interface FieldHours {
  freeCancellationHours: number;
  // Empty when the field is closed or the day is over.
  hours: HourSlot[];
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
  from?: string;
  to?: string;
  format?: FieldFormat;
  indoor?: boolean;
  priceFromMinor?: number;
  priceToMinor?: number;
  amenities?: Amenity[];
  latitude?: number;
  longitude?: number;
  complexId?: string;
}

// One point per complex. The price is the lowest one of its fields.
export interface MapPoint {
  complexId: string;
  latitude: number;
  longitude: number;
  priceFromMinor: number;
}

export const fieldPhotoUrl = (photoId: string) => `${API_URL}/api/v1/fields/photos/${photoId}`;

export const fieldsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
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
      providesTags: ["Hours"],
    }),

    getFieldMap: build.query<MapPoint[], FieldFilters>({
      query: (params) => ({ url: "/fields/map", params }),
      transformResponse: ({ points }: { points: MapPoint[] }) => points,
    }),

    // Only the number for the button of the filters.
    getFieldCount: build.query<number, FieldFilters>({
      query: (filters) => ({ url: "/fields", params: { ...filters, pageSize: 1 } }),
      transformResponse: (page: FieldPage) => page.total,
    }),

    getField: build.query<Field, string>({
      query: (id) => `/fields/${id}`,
      transformResponse: ({ field }: { field: Field }) => field,
    }),

    getFieldHours: build.query<FieldHours, { id: string; date: string }>({
      query: ({ id, date }) => ({ url: `/fields/${id}/hours`, params: { date } }),
      providesTags: ["Hours"],
    }),
  }),
});

export const {
  useFindFieldsInfiniteQuery,
  useGetFieldMapQuery,
  useGetFieldCountQuery,
  useGetFieldQuery,
  useGetFieldHoursQuery,
} = fieldsApi;
