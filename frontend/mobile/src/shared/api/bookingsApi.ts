import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { uuid } from "expo";
import { baseApi } from "./baseApi";
import type { Problem } from "./types";

// A slot that is kept for the player while the match is being created.
export interface Hold {
  bookingId: string;
  fieldId: string;
  startsAt: string;
  endsAt: string;
  priceMinor: number;
  holdExpiresAt: string;
  serverTime: string;
}

interface Slot {
  fieldId: string;
  startsAt: string;
  endsAt: string;
}

const getCode = (error?: FetchBaseQueryError) => (error?.data as Problem | undefined)?.code;

export const bookingsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    holdSlot: build.mutation<Hold, Slot>({
      queryFn: async (slot, _api, _options, send) => {
        const request = {
          url: "/bookings/holds",
          method: "POST",
          body: { ...slot, requestId: uuid.v4() },
        };

        let result = await send(request);
        for (let repeat = 0; repeat < 3 && result.error; repeat++) {
          const code = getCode(result.error);
          if (code === "Bookings.HoldAlreadyActive") {
            // The player left another slot and has chosen this one, so the old one is given back.
            const current = await send("/bookings/holds/current");
            const old = current.data as Hold | undefined;
            if (old) await send({ url: `/bookings/holds/${old.bookingId}`, method: "DELETE" });
          } else if (code === "Bookings.NotReady") {
            // The match before this one is still being confirmed.
            await new Promise((resolve) => setTimeout(resolve, 300));
          } else break;
          result = await send(request);
        }

        return result.error ? { error: result.error } : { data: result.data as Hold };
      },
      invalidatesTags: ["Hours"],
    }),

    // The user id is only for the cache. An old hold must never be shown, so nothing is kept.
    getCurrentHold: build.query<Hold, string>({
      query: () => "/bookings/holds/current",
      keepUnusedDataFor: 0,
    }),

    releaseHold: build.mutation<null, string>({
      query: (bookingId) => ({ url: `/bookings/holds/${bookingId}`, method: "DELETE" }),
      invalidatesTags: ["Hours"],
    }),
  }),
});

export const { useHoldSlotMutation, useGetCurrentHoldQuery, useReleaseHoldMutation } = bookingsApi;
