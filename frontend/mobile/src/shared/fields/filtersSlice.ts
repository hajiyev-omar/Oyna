import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import { useSelector } from "react-redux";
import type { Amenity, FieldFilters, FieldFormat } from "@/shared/api/fieldsApi";
import { bakuDay } from "@/shared/lib/format";

// The end of the price slider means "without a limit".
export const MAX_PRICE = 200;

export interface Filters {
  search: string;
  // "2026-12-28", null for any day
  date: string | null;
  // Empty means any time
  from: string;
  to: string;
  format: FieldFormat | null;
  // null for both kinds
  indoor: boolean | null;
  // In AZN for an hour
  priceFrom: number;
  priceTo: number;
  amenities: Amenity[];
}

export const emptyFilters: Filters = {
  search: "",
  date: null,
  from: "",
  to: "",
  format: null,
  indoor: null,
  priceFrom: 0,
  priceTo: MAX_PRICE,
  amenities: [],
};

export const filtersSlice = createSlice({
  name: "filters",
  initialState: { ...emptyFilters, date: bakuDay(Date.now()) } as Filters,
  reducers: {
    filtersChanged: (state, action: PayloadAction<Partial<Filters>>) => ({
      ...state,
      ...action.payload,
    }),
  },
});

export const { filtersChanged } = filtersSlice.actions;

export const useFilters = () => useSelector((state: { filters: Filters }) => state.filters);

// A day that is already over becomes today: the app can stay open for days.
export const currentDate = ({ date }: Filters, today: string) =>
  date && date < today ? today : date;

// What the server gets.
export function toParams(filters: Filters, today: string): FieldFilters {
  const date = currentDate(filters, today) ?? undefined;
  const hasTime = date && (filters.from || filters.to);

  return {
    search: filters.search.trim() || undefined,
    date,
    // The server wants both times. The day of a field lasts from 06:00 to 06:00.
    from: hasTime ? filters.from || "06:00" : undefined,
    to: hasTime ? filters.to || "06:00" : undefined,
    format: filters.format ?? undefined,
    indoor: filters.indoor ?? undefined,
    priceFromMinor: filters.priceFrom > 0 ? filters.priceFrom * 100 : undefined,
    priceToMinor: filters.priceTo < MAX_PRICE ? filters.priceTo * 100 : undefined,
    amenities: filters.amenities,
  };
}
