import { readPhotoFile } from "@/shared/lib/photoFiles";
import type { OfflineEntry } from "@/shared/scanner/savedWork";
import { baseApi } from "./baseApi";
import type { ProfileForm } from "./profileApi";
import type { Problem } from "./types";

export interface WorkComplex {
  id: string;
  name: string;
  role: "Scanner" | "Manager";
  fieldCount: number;
  matchesToday: number;
}

// null until the captain makes the sides
type Side = "A" | "B" | null;

export interface DayPlayer {
  id: string;
  name: string;
  position: ProfileForm["position"];
  side: Side;
  hasPhoto: boolean;
  enteredAt: string | null;
  // Only in the list for working without internet, and only for players with a photo
  ticket: { id: string; secret: string } | null;
}

export interface DayMatch {
  id: string;
  fieldId: string;
  fieldName: string;
  format: string;
  startsAt: string;
  endsAt: string;
  entryOpensAt: string;
  captainName: string;
  takenSeats: number;
  entered: number;
  players: DayPlayer[];
}

export const manualReasons = ["PhoneOff", "NoPhone", "CodeNotRead", "Other"] as const;
export type ManualReason = (typeof manualReasons)[number];

interface ManualEntry {
  requestId: string;
  matchId: string;
  playerId: string;
  reason: ManualReason;
  // Needed for Other
  comment: string | null;
}

export interface Day {
  complexId: string;
  complexName: string;
  // The working day, from 06:00 to 06:00
  date: string;
  // The next 06:00: the saved list is deleted then
  endsAt: string;
  fields: { id: string; name: string }[];
  matches: DayMatch[];
  serverTime: string;
}

interface PlayerAtGate {
  id: string;
  name: string;
  position: ProfileForm["position"];
  hasPhoto: boolean;
}

// The code is right, but the player is in only after the staff confirm it.
export interface CheckIn {
  // null when the code was checked on the phone, without internet
  checkInId: string | null;
  scannedAt: string;
  player: PlayerAtGate;
  matchId: string;
  startsAt: string;
  fieldName: string;
  side: Side;
}

// Why the player is not let in. What else is sent depends on the code.
export interface Refusal extends Problem {
  code: string;
  player?: PlayerAtGate;
  enteredAt?: string;
  fieldName?: string;
  checkInId?: string;
  // Only when the code was checked on the phone
  matchId?: string;
  opensAt?: string;
  startsAt?: string;
}

interface Entry {
  checkInId: string;
  enteredAt: string;
}

interface PhotoArgs {
  matchId: string;
  playerId: string;
  // Do not wait for the server
  isOffline: boolean;
}

interface OfflineAnswer {
  requestId: string;
  result: "Entered" | "EnteredAgain" | "Refused";
  // Why it was refused
  code: string | null;
}

// People wait at the gate: after this time the phone goes on without internet.
const SHORT_TIMEOUT = 8000;

export const scannerApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache.
    getWorkComplexes: build.query<{ items: WorkComplex[] }, string>({
      query: () => "/scanner/complexes",
      providesTags: ["Scanner"],
    }),

    getDay: build.query<Day, { complexId: string; userId: string }>({
      query: ({ complexId }) => ({
        url: `/scanner/complexes/${complexId}/matches`,
        timeout: SHORT_TIMEOUT,
      }),
      providesTags: ["Scanner"],
    }),

    // The same with the tickets, to check codes without internet.
    getOfflineDay: build.query<{ day: Day; clockShift: number }, string>({
      query: (complexId) => `/scanner/complexes/${complexId}/offline-list`,
      transformResponse: (day: Day) => ({
        day,
        clockShift: Date.now() - Date.parse(day.serverTime),
      }),
      keepUnusedDataFor: 0,
    }),

    // The photo needs the token, so it is loaded here and not by the image itself. It is only kept while it is shown.
    getEntryPhoto: build.query<string, PhotoArgs>({
      queryFn: async ({ matchId, playerId, isOffline }, _api, _options, send) => {
        if (!isOffline) {
          const { data, error } = await send({
            url: `/scanner/matches/${matchId}/players/${playerId}/photo`,
            responseHandler: async (response) =>
              response.ok ? toDataUrl(await response.blob()) : response.json(),
            timeout: SHORT_TIMEOUT,
          });
          if (!error) return { data: data as string };
          if (!isConnectionError(error)) return { error };
        }
        const saved = await readPhotoFile(playerId).catch(() => undefined);
        if (saved) return { data: saved };
        return { error: { status: "FETCH_ERROR", error: "No saved photo" } };
      },
      keepUnusedDataFor: 0,
    }),

    scanTicket: build.mutation<CheckIn, { requestId: string; complexId: string; code: string }>({
      query: (body) => ({
        url: "/scanner/scans",
        method: "POST",
        body,
        timeout: SHORT_TIMEOUT,
      }),
    }),

    confirmEntry: build.mutation<Entry, string>({
      query: (id) => ({
        url: `/scanner/check-ins/${id}/confirm`,
        method: "POST",
        timeout: SHORT_TIMEOUT,
      }),
      invalidatesTags: ["Scanner"],
    }),

    rejectEntry: build.mutation<null, string>({
      query: (id) => ({ url: `/scanner/check-ins/${id}/reject`, method: "POST" }),
    }),

    readmit: build.mutation<Entry, string>({
      query: (id) => ({ url: `/scanner/check-ins/${id}/readmit`, method: "POST" }),
    }),

    enterByHand: build.mutation<Entry, ManualEntry>({
      query: (body) => ({
        url: "/scanner/manual-entries",
        method: "POST",
        body,
        timeout: SHORT_TIMEOUT,
      }),
      // After a refusal too: the list on the screen is old then.
      invalidatesTags: ["Scanner"],
    }),

    sendOfflineEntries: build.mutation<
      { results: OfflineAnswer[] },
      { complexId: string; entries: OfflineEntry[] }
    >({
      query: (body) => ({ url: "/scanner/offline-entries", method: "POST", body }),
      invalidatesTags: ["Scanner"],
    }),
  }),
});

const toDataUrl = (file: Blob) =>
  new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result as string);
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(file);
  });

export const isConnectionError = (error: unknown) =>
  ["FETCH_ERROR", "TIMEOUT_ERROR"].includes(String((error as { status?: unknown })?.status));

// 409 is an answer for the staff ("do not let in"), everything else is an ordinary error.
export function getRefusal(error: unknown) {
  const { status, data } = (error ?? {}) as { status?: unknown; data?: Refusal };
  return status === 409 && data?.code ? data : undefined;
}

export const {
  useGetWorkComplexesQuery,
  useGetDayQuery,
  useGetEntryPhotoQuery,
  useScanTicketMutation,
  useConfirmEntryMutation,
  useRejectEntryMutation,
  useReadmitMutation,
  useEnterByHandMutation,
} = scannerApi;
