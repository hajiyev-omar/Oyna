import { useLocalSearchParams } from "expo-router";
import { useEffect, useState } from "react";
import { useGetMatchQuery } from "@/shared/api/matchesApi";
import { useGetProfileQuery } from "@/shared/api/profileApi";
import { useGetTicketQuery, type Ticket } from "@/shared/api/ticketsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { getSavedTicket } from "@/shared/lib/savedTickets";
import { TicketView } from "@/shared/tickets/TicketView";
import { LoadState } from "@/shared/ui/LoadState";
import { goBack } from "@/shared/ui/ScreenHeader";

export default function TicketScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const userId = user?.id ?? "";
  const [saved, setSaved] = useState<Ticket>();
  const { data, error, refetch } = useGetTicketQuery(
    { matchId: id, userId },
    // The entry is written by the staff, and the ticket can be taken away.
    { skip: !user, refetchOnMountOrArgChange: true, pollingInterval: 20_000 },
  );
  const { data: profile } = useGetProfileQuery(userId, { skip: !user });
  const { data: match } = useGetMatchQuery({ id, userId }, { skip: !user });

  // The saved ticket is shown at once: at the field the internet can be slow or missing.
  useEffect(() => {
    getSavedTicket(id).then(setSaved, () => {});
  }, [id]);

  const isGone = error && "status" in error && error.status === 404;
  const ticket = isGone ? undefined : (data ?? saved);
  if (!ticket) return <LoadState error={error} onRetry={refetch} />;

  return <TicketView ticket={ticket} onBack={goBack} profile={profile} field={match?.field} />;
}
