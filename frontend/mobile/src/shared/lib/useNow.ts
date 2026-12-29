import { useEffect, useState } from "react";

// The clock of the phone, read again every `period` milliseconds.
export function useNow(period: number) {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), period);
    return () => clearInterval(timer);
  }, [period]);

  return now;
}
