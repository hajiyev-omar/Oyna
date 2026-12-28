import { useEffect, useState } from "react";
import { AppState } from "react-native";
import { bakuDay } from "./format";

// The app can stay open for days, so the date is checked again when the player comes back.
export function useToday() {
  const [today, setToday] = useState(() => bakuDay(Date.now()));

  useEffect(() => {
    const listener = AppState.addEventListener("change", () => setToday(bakuDay(Date.now())));
    return () => listener.remove();
  }, []);

  return today;
}
