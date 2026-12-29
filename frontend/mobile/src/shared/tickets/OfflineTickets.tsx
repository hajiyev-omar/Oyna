import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { View } from "react-native";
import type { Ticket } from "@/shared/api/ticketsApi";
import { getSavedTickets } from "@/shared/lib/savedTickets";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";

interface Props {
  onOpen: (ticket: Ticket) => void;
}

// The app was started without internet: the tickets that are on the phone can still be shown.
export function OfflineTickets({ onOpen }: Props) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const [tickets, setTickets] = useState<Ticket[]>([]);

  useEffect(() => {
    getSavedTickets().then(
      (saved) =>
        setTickets(
          saved.filter((ticket) => Date.parse(ticket.validUntil) > Date.now() - ticket.clockShift),
        ),
      () => {},
    );
  }, []);

  return (
    <View className="gap-2">
      {tickets.map((ticket) => (
        <Button
          key={ticket.matchId}
          variant="outline"
          icon="qr"
          title={`${t("ticket.short")} · ${dayLabel(ticket.startsAt)}`}
          onPress={() => onOpen(ticket)}
        />
      ))}
    </View>
  );
}
