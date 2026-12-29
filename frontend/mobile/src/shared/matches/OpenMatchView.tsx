import { uuid } from "expo";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import {
  useDeclineInvitationMutation,
  useJoinMatchMutation,
  type Match,
} from "@/shared/api/matchesApi";
import { useGetProfileQuery } from "@/shared/api/profileApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatRange, formatRating, pricePerPlayer } from "@/shared/lib/format";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";
import { MatchPlayers } from "./MatchPlayers";

// The match before it starts, for a player who has no place in it.
export function OpenMatchView({ match, userId }: { match: Match; userId: string }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { data: profile } = useGetProfileQuery(userId);
  // The same id for every try: after a lost answer the server does not join twice.
  const [requestId] = useState(() => uuid.v4());
  const [join, joining] = useJoinMatchMutation();

  const [decline, declining] = useDeclineInvitationMutation();

  async function declineInvitation() {
    const { error } = await decline(match.id);
    // A closed match cannot be seen without an invitation.
    if (!error) goBack();
  }

  const { field, me } = match;
  const isInvited = me.membership === "Invited";
  const isFull = match.takenSeats >= match.capacity;
  // An invited player gets a place at once and with any rating.
  const isByRequest = match.access === "OpenByRequest" && !isInvited;
  const isRefused = !me.ratingFits && !isInvited;

  const range = formatRange(match.ratingMin, match.ratingMax);
  const myRating =
    range && profile?.rating ? t("openMatch.yours", { value: formatRating(profile.rating) }) : null;
  const position = match.neededPosition && t(`profile.positions.${match.neededPosition}`);

  return (
    <Screen
      footer={
        <>
          <ErrorText error={joining.error ?? declining.error} />
          <Button
            title={t(isByRequest ? "openMatch.sendRequest" : "inviteCode.join")}
            // After success the match is read again, and this screen gives way to the next one.
            disabled={
              isFull || isRefused || joining.isLoading || joining.isSuccess || declining.isLoading
            }
            onPress={() => join({ matchId: match.id, requestId })}
          />
          {!isFull && !isRefused && (
            <Text className="text-center font-body text-xs text-text-secondary">
              {t(isByRequest ? "openMatch.requestHint" : "openMatch.joinHint")}
            </Text>
          )}
          {isInvited && (
            <Button
              variant="text"
              title={t("openMatch.decline")}
              disabled={joining.isLoading || joining.isSuccess || declining.isLoading}
              onPress={declineInvitation}
            />
          )}
        </>
      }
    >
      <ScreenHeader
        title={t(isInvited ? "openMatch.invitation" : "openMatch.title")}
        subtitle={dayLabel(match.startsAt)}
      />
      <View className="gap-3">
        <View className="flex-row items-center gap-3 rounded-2xl bg-ink px-4 py-3.5">
          <View className="h-12 w-12 items-center justify-center rounded-xl bg-brand">
            <Icon name="field" size={24} color="#b8e94a" />
          </View>
          <View className="flex-1">
            <Text className="font-body-bold text-base text-surface">
              {field.complexName} · {field.name}
            </Text>
            <Text className="font-body text-sm text-[#c9d6cf]">
              {[
                field.format.replace("x", "×"),
                t(field.indoor ? "fields.isIndoor" : "fields.isOutdoor"),
                field.district,
              ].join(" · ")}
            </Text>
          </View>
          <View className="items-end">
            <Text className="font-body-bold text-base text-lime">
              ≈ {pricePerPlayer(match.priceMinor, match.capacity)} AZN
            </Text>
            <Text className="font-body text-xs text-[#c9d6cf]">{t("openMatch.perPlayer")}</Text>
          </View>
        </View>

        {isFull ? (
          <Note tone="neutral">{t("errors.Matches.MatchFull")}</Note>
        ) : isInvited ? (
          <Note tone="success">{t("openMatch.invited")}</Note>
        ) : isRefused ? (
          <Note tone="neutral">{t("openMatch.ratingRefused")}</Note>
        ) : me.positionFits ? (
          <Note tone="success">{t("openMatch.fits")}</Note>
        ) : (
          <Note tone="info">{t("openMatch.otherPosition")}</Note>
        )}

        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <Row
            title={t("openMatch.rating")}
            value={[range || t("newMatch.anyRating"), myRating].filter(Boolean).join(" · ")}
            isChecked={me.ratingFits}
          />
          <Row
            title={t("openMatch.position")}
            value={position || t("newMatch.anyPosition")}
            isChecked={me.positionFits}
          />
          <Row
            title={t("openMatch.joining")}
            value={t(
              isByRequest
                ? "openMatch.byRequest"
                : match.access === "Closed"
                  ? "lobby.closedHint"
                  : "openMatch.atOnce",
            )}
            isLast
          />
        </View>

        <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
          {t("openMatch.players")} · {match.takenSeats} / {match.capacity}
        </Text>
        <MatchPlayers match={match} freeHint={t("openMatch.freeHint")} />
      </View>
    </Screen>
  );
}

interface RowProps {
  title: string;
  value: string;
  isChecked?: boolean;
  isLast?: boolean;
}

function Row({ title, value, isChecked, isLast }: RowProps) {
  return (
    <View
      className={`flex-row items-center justify-between gap-3 py-3 ${isLast ? "" : "border-b border-surface-muted"}`}
    >
      <Text className="font-body text-sm text-text-secondary">{title}</Text>
      <View className="flex-1 flex-row items-center justify-end gap-1">
        <Text className="shrink text-right font-body-bold text-sm text-ink">{value}</Text>
        {isChecked && <Icon name="check" size={16} color="#187a41" />}
      </View>
    </View>
  );
}
