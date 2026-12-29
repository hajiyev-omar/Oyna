import { deleteTicket, saveTicket } from "@/shared/lib/savedTickets";
import { baseApi } from "./baseApi";
import type { AuthState, Problem } from "./types";

interface TicketAnswer {
  id: string;
  matchId: string;
  // NoPhoto: nobody is let in without a photo.
  status: "NoPhoto" | "Active" | "Revoked";
  startsAt: string;
  opensAt: string;
  validUntil: string;
  complexName: string;
  fieldName: string;
  // Only for Active
  code: { secret: string; digits: number; period: number } | null;
  // Only for Revoked
  revoked: { reason: "Left" | "Removed" | "Blocked" | "Cancelled"; at: string } | null;
  enteredAt: string | null;
  serverTime: string;
}

export interface Ticket extends TicketAnswer {
  // How much the clock of the phone is ahead of the server, in milliseconds. The code needs the right time.
  clockShift: number;
}

export const ticketsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see this ticket.
    getTicket: build.query<Ticket, { matchId: string; userId: string }>({
      queryFn: async ({ matchId, userId }, api, _options, send) => {
        const url = `/matches/${matchId}/ticket`;
        let result = await send(url);
        for (let repeat = 0; repeat < 3 && result.error; repeat++) {
          // The player has got the place a moment ago.
          if ((result.error.data as Problem | undefined)?.code !== "Access.NotReady") break;
          await new Promise((resolve) => setTimeout(resolve, 300));
          result = await send(url);
        }

        if (result.error) {
          if (result.error.status === 404) await deleteTicket(matchId);
          return { error: result.error };
        }
        const answer = result.data as TicketAnswer;
        const ticket = { ...answer, clockShift: Date.now() - Date.parse(answer.serverTime) };
        // The player could sign out in the meantime. A full storage must not hide the ticket.
        const { user } = (api.getState() as { auth: AuthState }).auth;
        if (user?.id === userId) await saveTicket(ticket).catch(() => {});
        return { data: ticket };
      },
      providesTags: ["Matches", "Ticket"],
    }),
  }),
});

export const { useGetTicketQuery } = ticketsApi;
