import { createSlice, type PayloadAction } from "@reduxjs/toolkit";
import { useSelector } from "react-redux";
import { accountBlocked, signedOut } from "@/shared/auth/authSlice";
import type { SavedDay, SavedEntry } from "./savedWork";

interface RefusedEntry {
  requestId: string;
  playerName: string;
  code: string;
}

export interface OfflineState {
  day: SavedDay | null;
  // Not sent to the server yet
  entries: SavedEntry[];
  // The server has not accepted these, the staff should know
  refused: RefusedEntry[];
  // The app was started without internet, and the scanner was opened with the saved list.
  isOpenedOffline: boolean;
}

const initialState: OfflineState = {
  day: null,
  entries: [],
  refused: [],
  isOpenedOffline: false,
};

// What the scanner keeps to work without internet. The same is in the protected storage, see savedWork.ts.
export const offlineSlice = createSlice({
  name: "offline",
  initialState,
  reducers: {
    workRead: (state, { payload }: PayloadAction<Pick<OfflineState, "day" | "entries">>) => {
      state.day = payload.day;
      state.entries = payload.entries;
    },
    daySaved: (state, { payload }: PayloadAction<SavedDay | null>) => {
      state.day = payload;
    },
    entryAdded: (state, { payload }: PayloadAction<SavedEntry>) => {
      state.entries.push(payload);
    },
    entriesAnswered: (
      state,
      { payload }: PayloadAction<{ ids: string[]; refused: RefusedEntry[] }>,
    ) => {
      state.entries = state.entries.filter(({ requestId }) => !payload.ids.includes(requestId));
      state.refused.push(...payload.refused);
    },
    refusedSeen: (state) => {
      state.refused = [];
    },
    openedOffline: (state) => {
      state.isOpenedOffline = true;
    },
  },
  extraReducers: (builder) => {
    const close = (state: OfflineState) => ({ ...initialState, entries: state.entries });
    builder.addCase(signedOut, close).addCase(accountBlocked, close);
  },
});

export const { workRead, daySaved, entryAdded, entriesAnswered, refusedSeen, openedOffline } =
  offlineSlice.actions;

export const useOffline = () => useSelector((state: { offline: OfflineState }) => state.offline);
