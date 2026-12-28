import { useEffect, useState } from "react";
import { getLocation } from "./permissions";

// undefined until the phone gives its place, and for good when the player has not allowed it.
export function useLocation() {
  const [location, setLocation] = useState<Awaited<ReturnType<typeof getLocation>>>();

  useEffect(() => {
    // Without a place the list still works, it is only sorted by district.
    getLocation().then(setLocation, () => {});
  }, []);

  return location;
}
