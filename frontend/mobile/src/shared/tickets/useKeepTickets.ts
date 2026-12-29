import { useEffect } from "react";
import { useDispatch } from "react-redux";
import { useGetMyMatchesQuery } from "@/shared/api/matchesApi";
import { ticketsApi } from "@/shared/api/ticketsApi";
import type { AppDispatch } from "@/store/store";

// Loads the tickets of all coming matches while there is internet, so that they are on the phone at the field.
export function useKeepTickets(userId: string | undefined) {
  const dispatch = useDispatch<AppDispatch>();
  const { data } = useGetMyMatchesQuery(userId ?? "", { skip: !userId });

  useEffect(() => {
    if (!userId) return;
    for (const { id } of data?.upcoming ?? []) {
      dispatch(
        ticketsApi.endpoints.getTicket.initiate(
          { matchId: id, userId },
          { subscribe: false, forceRefetch: true },
        ),
      );
    }
  }, [data, dispatch, userId]);
}
