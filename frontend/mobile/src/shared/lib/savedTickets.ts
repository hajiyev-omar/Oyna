import type { Ticket } from "@/shared/api/ticketsApi";
import { deleteItemAsync, getItemAsync, setItemAsync } from "./storage";

// Tickets stay in the protected storage of the phone, because there may be no internet at the field.
// Every ticket has its own key: a long value can be refused by the phone.
const LIST = "tickets";
const keyOf = (matchId: string) => `ticket.${matchId}`;

const getIds = async () => JSON.parse((await getItemAsync(LIST)) ?? "[]") as string[];

// Changes go one after another, so that two tickets saved together do not lose each other in the list.
let last: Promise<unknown> = Promise.resolve();
function inTurn(change: () => Promise<void>) {
  const next = last.then(change);
  last = next.catch(() => {});
  return next;
}

export async function getSavedTicket(matchId: string) {
  const value = await getItemAsync(keyOf(matchId));
  return value ? (JSON.parse(value) as Ticket) : undefined;
}

export async function getSavedTickets() {
  const tickets = await Promise.all((await getIds()).map(getSavedTicket));
  return tickets
    .filter((ticket) => ticket !== undefined)
    .sort((a, b) => Date.parse(a.startsAt) - Date.parse(b.startsAt));
}

export const saveTicket = (ticket: Ticket) =>
  inTurn(async () => {
    await setItemAsync(keyOf(ticket.matchId), JSON.stringify(ticket));
    const others: string[] = [];
    for (const id of await getIds()) {
      if (id === ticket.matchId) continue;
      const saved = await getSavedTicket(id);
      // Tickets of old matches are not needed any more.
      if (saved && Date.parse(saved.validUntil) > Date.now()) others.push(id);
      else await deleteItemAsync(keyOf(id));
    }
    await setItemAsync(LIST, JSON.stringify([...others, ticket.matchId]));
  });

export const deleteTicket = (matchId: string) =>
  inTurn(async () => {
    await deleteItemAsync(keyOf(matchId));
    await setItemAsync(LIST, JSON.stringify((await getIds()).filter((id) => id !== matchId)));
  });

export const deleteTickets = () =>
  inTurn(async () => {
    for (const id of await getIds()) await deleteItemAsync(keyOf(id));
    await deleteItemAsync(LIST);
  });
