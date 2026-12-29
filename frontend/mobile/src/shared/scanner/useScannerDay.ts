import { useMemo } from "react";
import { isConnectionError, useGetDayQuery, type Day } from "@/shared/api/scannerApi";
import { useAuth } from "@/shared/auth/authSlice";
import { useNow } from "@/shared/lib/useNow";
import { useOffline } from "./offlineSlice";
import type { SavedEntry } from "./savedWork";

// The working day for all screens of the scanner: from the server, or the saved one without internet.
export function useScannerDay(complexId: string) {
  const { user } = useAuth();
  const { day: savedDay, entries } = useOffline();
  const now = useNow(15_000);
  const { data, error, refetch, fulfilledTimeStamp } = useGetDayQuery(
    { complexId, userId: user?.id ?? "" },
    { skip: !user, refetchOnMountOrArgChange: true, pollingInterval: 15_000 },
  );

  const saved = savedDay?.day.complexId === complexId ? savedDay : null;
  const isOffline = !user || isConnectionError(error);
  const clockShift =
    data && fulfilledTimeStamp
      ? fulfilledTimeStamp - Date.parse(data.serverTime)
      : (saved?.clockShift ?? 0);
  const source = data ?? (isOffline ? saved?.day : undefined);

  const day = useMemo(
    () => source && withEntries(source, entries, new Date(now - clockShift).toISOString()),
    [source, entries, now, clockShift],
  );

  return {
    day,
    saved,
    isOffline,
    unsentCount: entries.filter((entry) => entry.complexId === complexId).length,
    // Without internet the saved list is enough.
    error: day && isOffline ? undefined : error,
    refetch: () => {
      if (user) refetch();
    },
  };
}

// Players who were let in without internet are in for this phone, before the server knows it.
function withEntries(day: Day, entries: SavedEntry[], serverTime: string): Day {
  const matches = day.matches.map((match) => {
    const players = match.players.map((player) => ({
      ...player,
      enteredAt:
        player.enteredAt ??
        entries.find((entry) => entry.matchId === match.id && entry.playerId === player.id)
          ?.enteredAt ??
        null,
    }));
    const added = players.filter(
      ({ enteredAt }, index) => enteredAt && !match.players[index].enteredAt,
    ).length;
    return { ...match, players, entered: match.entered + added };
  });
  return { ...day, matches, serverTime };
}
