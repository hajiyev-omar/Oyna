import { useEffect } from "react";
import { useDispatch } from "react-redux";
import { authApi } from "@/shared/api/authApi";
import { useAuth } from "@/shared/auth/authSlice";
import type { AppDispatch } from "@/store/store";
import { useOffline } from "./offlineSlice";
import { dropDay, isDayOver, sendOfflineEntries } from "./offlineWork";

const PERIOD = 15_000;

// Works while the app is open, on every screen: sends saved entries and forgets the list of a finished day.
export function useOfflineWork() {
  const dispatch = useDispatch<AppDispatch>();
  const { user } = useAuth();
  const { day, entries, isOpenedOffline } = useOffline();
  const isWaiting = !!user && entries.some(({ userId }) => userId === user.id);
  const needsSession = isOpenedOffline && !user;

  useEffect(() => {
    if (!day) return;
    const check = () => {
      if (isDayOver(day)) dispatch(dropDay());
    };
    check();
    const timer = setInterval(check, PERIOD);
    return () => clearInterval(timer);
  }, [day, dispatch]);

  useEffect(() => {
    if (!isWaiting) return;
    dispatch(sendOfflineEntries());
    const timer = setInterval(() => dispatch(sendOfflineEntries()), PERIOD);
    return () => clearInterval(timer);
  }, [isWaiting, dispatch]);

  // The app was started without internet: sign in as soon as it is back.
  useEffect(() => {
    if (!needsSession) return;
    const timer = setInterval(() => dispatch(authApi.endpoints.restoreSession.initiate()), PERIOD);
    return () => clearInterval(timer);
  }, [needsSession, dispatch]);
}
