import { useLocalSearchParams } from "expo-router";
import { useGetTeamQuery } from "@/shared/api/teamsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { TeamEditor } from "@/shared/teams/TeamEditor";
import { LoadState } from "@/shared/ui/LoadState";

export default function EditTeamScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const {
    data: team,
    error,
    refetch,
  } = useGetTeamQuery({ id, userId: user?.id ?? "" }, { skip: !user });

  if (!team) return <LoadState error={error} onRetry={refetch} />;
  const { name, district, format, joinPolicy } = team;
  return <TeamEditor team={team} initial={{ name, district, format, joinPolicy }} />;
}
