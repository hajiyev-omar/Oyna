import { useEffect, useState } from "react";

// Gives the value only after the user has stopped typing.
export function useDebounced(value: string) {
  const [debounced, setDebounced] = useState(value);

  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), 400);
    return () => clearTimeout(timer);
  }, [value]);

  return debounced;
}
