import type { Day, ManualReason } from "@/shared/api/scannerApi";
import { deleteBigItem, getBigItem, setBigItem } from "@/shared/lib/bigStorage";
import { deletePhotoFiles } from "@/shared/lib/photoFiles";

// The list of the working day with the tickets, to check codes without internet.
export interface SavedDay {
  userId: string;
  // How much the clock of the phone is ahead of the server, in milliseconds.
  clockShift: number;
  day: Day;
}

// The time of the server, counted on the phone.
export const serverTimeNow = ({ clockShift }: SavedDay) =>
  new Date(Date.now() - clockShift).toISOString();

// A player who was let in without internet. With `code` it is an entry by QR, with `reason` by hand.
export interface OfflineEntry {
  requestId: string;
  matchId: string;
  playerId: string;
  // In the time of the server
  enteredAt: string;
  code: string | null;
  reason: ManualReason | null;
  comment: string | null;
}

export interface SavedEntry extends OfflineEntry {
  userId: string;
  complexId: string;
  playerName: string;
}

const DAY = "scannerDay";
const ENTRIES = "scannerEntries";

// Changes go one after another, otherwise two of them can mix their parts.
let last: Promise<unknown> = Promise.resolve();
function inTurn(change: () => Promise<void>) {
  const next = last.then(change);
  last = next.catch(() => {});
  return next;
}

const read = async <T>(key: string) => JSON.parse((await getBigItem(key)) ?? "null") as T | null;

export const readDay = () => read<SavedDay>(DAY);
export const readEntries = async () => (await read<SavedEntry[]>(ENTRIES)) ?? [];

export const writeDay = (day: SavedDay) => inTurn(() => setBigItem(DAY, JSON.stringify(day)));
export const writeEntries = (entries: SavedEntry[]) =>
  inTurn(() => setBigItem(ENTRIES, JSON.stringify(entries)));

// The secrets and the photos must not stay on the phone after the working day or after signing out.
// Entries that are not sent yet stay: they are sent when the same person signs in again.
export const deleteDay = () =>
  inTurn(async () => {
    deletePhotoFiles();
    await deleteBigItem(DAY);
  });
