import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { DayMatch } from "@/shared/api/scannerApi";
import { bakuTime } from "@/shared/lib/format";

const SHORT_LIST = 4;

interface Props {
  match: DayMatch;
  serverTime: string;
  onLetIn: (playerId: string) => void;
}

export function DayMatchCard({ match, serverTime, onLetIn }: Props) {
  const { t } = useTranslation();
  const now = Date.parse(serverTime);
  const isSoon = now < Date.parse(match.entryOpensAt);
  const isEntryOpen = !isSoon && now < Date.parse(match.endsAt);
  const isFull = match.entered >= match.takenSeats;

  // Until the staff touch it, the match that is let in now is open by itself.
  const [choice, setChoice] = useState<boolean>();
  const [isWhole, setIsWhole] = useState(false);
  const isOpen = choice ?? isEntryOpen;

  // Those who are not in yet come first: the staff look for them.
  const players = [...match.players].sort((a, b) => Number(!!a.enteredAt) - Number(!!b.enteredAt));
  const shown = isWhole ? players : players.slice(0, SHORT_LIST);

  return (
    <View className="rounded-2xl border border-border bg-surface px-4">
      <Pressable
        accessibilityRole="button"
        accessibilityState={{ expanded: isOpen }}
        onPress={() => setChoice(!isOpen)}
        className="min-h-[52px] flex-row items-center gap-3 py-2.5 active:opacity-80"
      >
        <Text className="font-body-bold text-base text-ink">{bakuTime(match.startsAt)}</Text>
        <Text numberOfLines={1} className="flex-1 font-body text-sm text-text-secondary">
          {match.captainName} · {match.format.replace("x", "×")}
        </Text>
        {isSoon ? (
          <Badge
            tone="neutral"
            title={t("scanner.entryAt", { time: bakuTime(match.entryOpensAt) })}
          />
        ) : (
          <Badge
            tone={isFull ? "success" : "warning"}
            title={t("scanner.enteredOf", { entered: match.entered, total: match.takenSeats })}
          />
        )}
      </Pressable>

      {isOpen && (
        <View className="pb-2">
          {shown.map((player) => (
            <View
              key={player.id}
              className="min-h-[52px] flex-row items-center gap-3 border-t border-surface-muted py-1"
            >
              <View className="h-9 w-9 items-center justify-center rounded-full bg-surface-muted">
                <Text className="font-body-bold text-sm text-ink">{player.name.slice(0, 1)}</Text>
              </View>
              <Text className="flex-1 font-body-bold text-base text-ink">{player.name}</Text>
              {player.enteredAt ? (
                <Badge tone="success" title={t("scanner.isIn")} />
              ) : !player.hasPhoto ? (
                <Badge tone="warning" title={t("ticket.noPhoto")} />
              ) : isEntryOpen ? (
                <Pressable
                  accessibilityRole="button"
                  accessibilityLabel={`${t("scanner.byHand")}: ${player.name}`}
                  onPress={() => onLetIn(player.id)}
                  className="h-11 justify-center rounded-xl border-[1.5px] border-ink px-3 active:opacity-80"
                >
                  <Text className="font-body-bold text-sm text-ink">{t("scanner.byHand")}</Text>
                </Pressable>
              ) : (
                !isSoon && <Badge tone="neutral" title={t("scanner.notIn")} />
              )}
            </View>
          ))}
          {players.length > SHORT_LIST && (
            <Pressable
              accessibilityRole="button"
              onPress={() => setIsWhole(!isWhole)}
              className="h-11 justify-center border-t border-surface-muted active:opacity-80"
            >
              <Text className="font-body-bold text-sm text-brand">
                {isWhole
                  ? t("scanner.fewer")
                  : t("scanner.morePlayers", { value: players.length - SHORT_LIST })}
              </Text>
            </Pressable>
          )}
        </View>
      )}
    </View>
  );
}

const badges = {
  success: { box: "bg-brand-soft", text: "text-brand-pressed" },
  warning: { box: "bg-warning-soft", text: "text-warning-text" },
  neutral: { box: "bg-surface-muted", text: "text-text-secondary" },
};

function Badge({ tone, title }: { tone: keyof typeof badges; title: string }) {
  return (
    <View className={`h-[26px] justify-center rounded-lg px-2.5 ${badges[tone].box}`}>
      <Text className={`font-body-bold text-xs ${badges[tone].text}`}>{title}</Text>
    </View>
  );
}
