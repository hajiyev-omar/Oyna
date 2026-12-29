import { useEffect, useState } from "react";

// Seconds until the moment, by the clock of the phone. It stays right after the app was in the background.
export function useSecondsLeft(endsAt: number) {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);

  return Math.max(0, Math.ceil((endsAt - now) / 1000));
}
