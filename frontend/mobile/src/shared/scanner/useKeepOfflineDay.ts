import { useEffect, useRef } from "react";
import { useDispatch } from "react-redux";
import type { Day } from "@/shared/api/scannerApi";
import { useAuth } from "@/shared/auth/authSlice";
import type { AppDispatch } from "@/store/store";
import { loadOfflineDay } from "./offlineWork";

const PERIOD = 5 * 60_000;

// While there is internet, keeps the list with the tickets on the phone fresh.
export function useKeepOfflineDay(day: Day | undefined, isOffline: boolean) {
  const dispatch = useDispatch<AppDispatch>();
  const { user } = useAuth();
  const userId = user?.id;
  const complexId = day?.complexId;
  const last = useRef({ key: "", time: 0 });
  // Somebody has joined, left or added a photo: the saved list is old.
  const key = day?.matches
    .flatMap(({ id, players }) => [id, ...players.map((player) => player.id + player.hasPhoto)])
    .join();
  const time = day?.serverTime;

  useEffect(() => {
    if (!userId || !complexId || isOffline || key === undefined) return;
    if (last.current.key === key && Date.now() - last.current.time < PERIOD) return;
    last.current = { key, time: Date.now() };
    dispatch(loadOfflineDay(complexId, userId));
  }, [dispatch, userId, complexId, isOffline, key, time]);
}
