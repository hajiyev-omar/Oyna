import { useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useAuth } from "@/shared/auth/authSlice";
import type { GamesMode } from "@/shared/matches/GamesHeader";
import { MyGames } from "@/shared/matches/MyGames";
import { emptyFilters, OpenGames } from "@/shared/matches/OpenGames";

export default function GamesScreen() {
  const { mode } = useLocalSearchParams<{ mode?: GamesMode }>();
  const { user } = useAuth();
  const [filters, setFilters] = useState(emptyFilters);

  if (mode === "mine" && user) return <MyGames userId={user.id} />;
  return <OpenGames filters={filters} onFiltersChange={setFilters} />;
}
