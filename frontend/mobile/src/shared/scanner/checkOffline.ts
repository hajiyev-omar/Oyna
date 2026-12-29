import { TOTP } from "otpauth";
import type { CheckIn, Day, Refusal } from "@/shared/api/scannerApi";
import type { SavedDay } from "./savedWork";

// The same rules and the same order as on the server, but only for what is in the saved list.
export function checkOffline(saved: SavedDay, day: Day, text: string): CheckIn | Refusal {
  const now = Date.now() - saved.clockShift;
  const [, ticketId, code] = /^(?:OYNA1\.([0-9a-f-]{36})\.)?(\d{8})$/i.exec(text.trim()) ?? [];
  if (!code) return { code: "Access.CodeInvalid" };

  // One period before and after its own, like on the server.
  const isRight = (secret: string) =>
    new TOTP({ secret, digits: 8, period: 15 }).validate({
      token: code,
      timestamp: now,
      window: 1,
    }) !== null;

  const all = saved.day.matches.flatMap((match) =>
    match.players.map((player) => ({ match, player, ticket: player.ticket })),
  );
  const found = all.filter(({ ticket }) =>
    ticketId ? ticket?.id === ticketId.toLowerCase() : ticket && isRight(ticket.secret),
  );
  // Another complex, another day, or the player has joined after the list was loaded: the phone cannot know.
  if (found.length === 0) return { code: ticketId ? "Access.NotInList" : "Access.CodeInvalid" };
  const [{ match, player, ticket }] = found;
  // Two players with the same digits: the next ones will differ.
  if (found.length > 1 || !ticket || !isRight(ticket.secret)) return { code: "Access.CodeExpired" };

  const { startsAt, fieldName, entryOpensAt, endsAt } = match;
  if (now < Date.parse(entryOpensAt)) {
    return { code: "Access.TooEarly", player, opensAt: entryOpensAt };
  }
  if (now >= Date.parse(endsAt)) return { code: "Access.MatchOver", player };
  if (player.id === saved.userId) return { code: "Access.OwnEntry" };

  // The list on the screen knows the entries of this phone too.
  const enteredAt =
    day.matches.find(({ id }) => id === match.id)?.players.find(({ id }) => id === player.id)
      ?.enteredAt ?? player.enteredAt;
  if (enteredAt) {
    return { code: "Access.TicketUsed", player, enteredAt, fieldName, matchId: match.id };
  }

  return {
    checkInId: null,
    scannedAt: new Date(now).toISOString(),
    player,
    matchId: match.id,
    startsAt,
    fieldName,
    side: player.side,
  };
}
