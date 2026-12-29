import { useGetProfileQuery } from "@/shared/api/profileApi";
import { useAuth } from "@/shared/auth/authSlice";
import { TeamEditor } from "@/shared/teams/TeamEditor";
import { LoadState } from "@/shared/ui/LoadState";

export default function NewTeamScreen() {
  const { user } = useAuth();
  const { data: profile, error, refetch } = useGetProfileQuery(user?.id ?? "", { skip: !user });

  if (!profile) return <LoadState error={error} onRetry={refetch} />;
  return (
    <TeamEditor
      initial={{ name: "", district: profile.district, format: "5x5", joinPolicy: "ByRequest" }}
    />
  );
}
