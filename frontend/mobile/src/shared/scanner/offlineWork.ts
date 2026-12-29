import type { ThunkAction, UnknownAction } from "@reduxjs/toolkit";
import { uuid } from "expo";
import { scannerApi } from "@/shared/api/scannerApi";
import type { AuthState } from "@/shared/api/types";
import { hasPhotoFile, savePhotoFile } from "@/shared/lib/photoFiles";
import { daySaved, entriesAnswered, entryAdded, workRead, type OfflineState } from "./offlineSlice";
import {
  deleteDay,
  readDay,
  readEntries,
  writeDay,
  writeEntries,
  type OfflineEntry,
  type SavedEntry,
} from "./savedWork";

type State = { auth: AuthState; offline: OfflineState };
type Thunk<T = void> = ThunkAction<Promise<T>, State, unknown, UnknownAction>;

// The server takes at most this many in one call.
const MAX_ENTRIES = 200;

export const isDayOver = ({ day, clockShift }: NonNullable<OfflineState["day"]>) =>
  Date.now() - clockShift >= Date.parse(day.endsAt);

// Once, when the app starts.
export const readSavedWork = (): Thunk => async (dispatch) => {
  const [day, entries] = await Promise.all([
    readDay().catch(() => null),
    readEntries().catch(() => []),
  ]);
  dispatch(workRead({ day, entries }));
  if (day && isDayOver(day)) await dispatch(dropDay());
};

export const dropDay = (): Thunk => async (dispatch) => {
  dispatch(daySaved(null));
  await deleteDay().catch(() => {});
};

// Loads the list with the tickets and then the photos.
export const loadOfflineDay =
  (complexId: string, userId: string): Thunk =>
  async (dispatch, getState) => {
    const query = scannerApi.endpoints.getOfflineDay.initiate(complexId, {
      subscribe: false,
      forceRefetch: true,
    });
    const { data } = await dispatch(query);
    // The person could sign out in the meantime.
    const isHere = () => getState().auth.user?.id === userId;
    if (!data || !isHere()) return;

    const old = getState().offline.day;
    const isOther = old?.day.complexId !== complexId || old.day.date !== data.day.date;
    if (old && isOther) await dispatch(dropDay());
    const saved = { ...data, userId };
    dispatch(daySaved(saved));
    await writeDay(saved).catch(() => {});

    for (const match of data.day.matches) {
      if (Date.parse(match.endsAt) < Date.parse(data.day.serverTime)) continue;
      for (const { id: playerId, hasPhoto } of match.players) {
        if (!hasPhoto || hasPhotoFile(playerId)) continue;
        const photo = await dispatch(
          scannerApi.endpoints.getEntryPhoto.initiate(
            { matchId: match.id, playerId, isOffline: false },
            { subscribe: false },
          ),
        );
        // Another complex or another person now: these photos are not needed.
        if (!isHere() || getState().offline.day?.day.complexId !== complexId) return;
        if (photo.data) await savePhotoFile(playerId, photo.data).catch(() => {});
      }
    }
  };

const saveEntries = (): Thunk => async (_, getState) =>
  writeEntries(getState().offline.entries).catch(() => {});

export const addOfflineEntry =
  (entry: Omit<OfflineEntry, "requestId">, playerName: string): Thunk =>
  async (dispatch, getState) => {
    const { day } = getState().offline;
    if (!day) return;
    const { userId } = day;
    const { complexId } = day.day;
    dispatch(entryAdded({ ...entry, requestId: uuid.v4(), userId, complexId, playerName }));
    await dispatch(saveEntries());
  };

const isMine = (state: State, entry: SavedEntry) => entry.userId === state.auth.user?.id;

let sending: Promise<void> | null = null;

// Sends the entries that were made without internet. Safe to repeat: every entry has its own requestId.
export const sendOfflineEntries = (): Thunk => (dispatch) => {
  sending ??= dispatch(send()).finally(() => {
    sending = null;
  });
  return sending;
};

const send = (): Thunk => async (dispatch, getState) => {
  const mine = getState().offline.entries.filter((entry) => isMine(getState(), entry));
  for (const complexId of new Set(mine.map((entry) => entry.complexId))) {
    const entries = mine.filter((entry) => entry.complexId === complexId).slice(0, MAX_ENTRIES);
    const { data, error } = await dispatch(
      scannerApi.endpoints.sendOfflineEntries.initiate({
        complexId,
        entries: entries.map(
          ({ requestId, matchId, playerId, enteredAt, code, reason, comment }) => ({
            requestId,
            matchId,
            playerId,
            enteredAt,
            code,
            reason,
            comment,
          }),
        ),
      }),
    );

    const isRemoved = error && "status" in error && error.status === 403;
    const answers = isRemoved
      ? // The owner has removed this person, so the server will never take these.
        entries.map(({ requestId }) => ({ requestId, code: "Access.NotYourComplex" }))
      : // "NotReady" is not an answer yet: this entry is sent again.
        (data?.results ?? []).filter(({ code }) => code !== "Access.NotReady");
    if (answers.length === 0) continue;

    dispatch(
      entriesAnswered({
        ids: answers.map(({ requestId }) => requestId),
        refused: answers.flatMap(({ requestId, code }) => {
          const entry = entries.find((item) => item.requestId === requestId);
          return code && entry ? [{ requestId, code, playerName: entry.playerName }] : [];
        }),
      }),
    );
    await dispatch(saveEntries());
  }
};

// Nobody else can send them, so signing out has to wait for the internet.
export const hasUnsentEntries = (): Thunk<boolean> => async (dispatch, getState) => {
  await dispatch(sendOfflineEntries());
  return getState().offline.entries.some((entry) => isMine(getState(), entry));
};
