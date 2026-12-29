import { router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Share, Text, View } from "react-native";
import {
  useGetInviteLinkQuery,
  useGetMatchQuery,
  useLeaveMatchMutation,
  type Match,
} from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { useLeaveTerms } from "@/shared/matches/useLeaveTerms";
import { Button } from "@/shared/ui/Button";
import { InfoRow } from "@/shared/ui/InfoRow";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { RadioCard } from "@/shared/ui/RadioCard";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function LeaveScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const { data, error, refetch, fulfilledTimeStamp } = useGetMatchQuery(
    { id, userId: user?.id ?? "" },
    { skip: !user },
  );

  if (!data || !user) return <LoadState error={error} onRetry={refetch} />;
  const clockShift = (fulfilledTimeStamp ?? 0) - Date.parse(data.serverTime);
  return <Leave match={data} userId={user.id} clockShift={clockShift} />;
}

interface Props {
  match: Match;
  userId: string;
  clockShift: number;
}

function Leave({ match, userId, clockShift }: Props) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { isFree, timeLeft, freeTime } = useLeaveTerms(match, userId, clockShift);
  const [isForFriend, setIsForFriend] = useState(false);
  const [leave, leaving] = useLeaveMatchMutation();
  // It is read before leaving: only players of the match can get the link.
  const link = useGetInviteLinkQuery(match.id, { skip: !isForFriend });

  const isClosed = match.access === "Closed";
  const time = dayLabel(match.startsAt);

  async function submit() {
    const { error } = await leave(match.id);
    if (error) return;
    if (!isFree && isForFriend && link.data) {
      const place = `${time}, ${match.field.complexName} · ${match.field.name}`;
      // A closed share window is not an error, and some browsers have none.
      await Share.share({ message: t("invite.message", { place, ...link.data }) }).catch(() => {});
    }
    router.dismissTo({ pathname: "/games", params: { mode: "mine" } });
  }

  return (
    <Screen
      footer={
        <>
          <ErrorText error={leaving.error ?? (isForFriend ? link.error : undefined)} />
          <Button
            variant="danger"
            title={t("leave.confirm")}
            disabled={
              leaving.isLoading || leaving.isSuccess || (!isFree && isForFriend && !link.data)
            }
            onPress={submit}
          />
          <Button variant="text" title={t("leave.stay")} onPress={goBack} />
        </>
      }
    >
      <ScreenHeader title={t("leave.title")} subtitle={`${time} · ${match.field.complexName}`} />
      <View className="gap-3.5">
        {isFree ? (
          <Note tone="success">{t("leave.free")}</Note>
        ) : (
          <>
            <Note tone="warning">{t("leave.late")}</Note>
            <View accessibilityRole="radiogroup" className="gap-2">
              <Text className="font-body-bold text-sm text-ink">{t("leave.question")}</Text>
              <RadioCard
                title={t("leave.anyone")}
                text={t(isClosed ? "leave.anyoneClosed" : "leave.anyoneOpen")}
                selected={!isForFriend}
                onPress={() => setIsForFriend(false)}
              />
              <RadioCard
                title={t("leave.friend")}
                text={t("leave.friendHint")}
                selected={isForFriend}
                onPress={() => setIsForFriend(true)}
              />
            </View>
          </>
        )}
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <InfoRow title={t("leave.timeLeft")} value={timeLeft} />
          <InfoRow
            title={t("leave.rating")}
            value={t(isFree ? "leave.ratingSame" : "leave.ratingFalls")}
            isLast
          />
        </View>
        {isFree && (
          <>
            <Text className="font-body text-sm text-text-secondary">
              {t(isClosed ? "leave.seatClosed" : "leave.seatOpen")}
            </Text>
            <Text className="font-body text-xs text-text-secondary">
              {t("leave.rule", { time: freeTime })}
            </Text>
          </>
        )}
      </View>
    </Screen>
  );
}
