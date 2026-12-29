import { uuid } from "expo";
import { router } from "expo-router";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, Pressable, Text, View } from "react-native";
import {
  useGetCurrentHoldQuery,
  useReleaseHoldMutation,
  type Hold,
} from "@/shared/api/bookingsApi";
import { useGetFieldQuery, type Field } from "@/shared/api/fieldsApi";
import { useCreateMatchMutation } from "@/shared/api/matchesApi";
import type { Problem } from "@/shared/api/types";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import {
  bakuDay,
  bakuTime,
  dayName,
  formatDay,
  formatPrice,
  formatTimer,
} from "@/shared/lib/format";
import { useSecondsLeft } from "@/shared/lib/useSecondsLeft";
import { ConditionsForm, emptyConditions, toConditions } from "@/shared/matches/ConditionsForm";
import { HoldExpired } from "@/shared/matches/HoldExpired";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";

// The slot is read from the server, so the form also opens after a restart of the app.
export default function NewMatchScreen() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const hold = useGetCurrentHoldQuery(user?.id ?? "", { skip: !user });
  const field = useGetFieldQuery(hold.data?.fieldId ?? "", { skip: !hold.data });

  if (hold.data && field.data) {
    return (
      <NewMatch hold={hold.data} field={field.data} receivedAt={hold.fulfilledTimeStamp ?? 0} />
    );
  }

  const error = hold.error ?? field.error;
  return (
    <View className="flex-1 justify-center gap-4 bg-background px-5">
      {error ? (
        <>
          <ErrorText error={error} />
          <Button
            title={t("common.retry")}
            onPress={() => (hold.error ? hold.refetch() : field.refetch())}
          />
          <Button variant="text" title={t("common.back")} onPress={goBack} />
        </>
      ) : (
        <ActivityIndicator color="#187a41" />
      )}
    </View>
  );
}

const goBack = () => (router.canGoBack() ? router.back() : router.replace("/"));

interface Props {
  hold: Hold;
  field: Field;
  // When the hold came, by the clock of the phone.
  receivedAt: number;
}

function NewMatch({ hold, field, receivedAt }: Props) {
  const { t } = useTranslation();
  const [conditions, setConditions] = useState(emptyConditions);
  // One id for the whole form: a repeat after a lost answer does not create a second match.
  const [requestId] = useState(() => uuid.v4());
  const [createMatch, { isLoading, error }] = useCreateMatchMutation();
  const [releaseHold] = useReleaseHoldMutation();
  const isCreated = useRef(false);

  // The clock of the phone can be wrong, so only the difference of the server times is used.
  const secondsLeft = useSecondsLeft(
    receivedAt + Date.parse(hold.holdExpiresAt) - Date.parse(hold.serverTime),
  );

  // Leaving the form in any way gives the slot back.
  useEffect(
    () => () => {
      if (!isCreated.current) releaseHold(hold.bookingId);
    },
    [hold.bookingId, releaseHold],
  );

  async function create() {
    const result = await createMatch({
      requestId,
      bookingId: hold.bookingId,
      ...toConditions(conditions),
    });
    const code = getCode(result.error);
    // The last two mean that the match was created before, only the answer was lost.
    if (!result.error || code === "Matches.AlreadyCreated" || code === "Matches.RequestIdReused") {
      isCreated.current = true;
      router.dismissTo("/");
    }
  }

  const code = getCode(error);
  const isExpired = code === "Matches.HoldExpired" || code === "Matches.HoldNotFound";
  if (isExpired || (secondsLeft === 0 && !isLoading)) {
    return <HoldExpired hold={hold} field={field} />;
  }

  const day = bakuDay(hold.startsAt);
  // Two teams: "5x5" is 10 players.
  const players = parseInt(field.format) * 2;
  const share = Math.round(hold.priceMinor / players / 10) * 10;

  return (
    <Screen
      footer={
        <>
          <ErrorText error={error} />
          <Button title={t("newMatch.create")} disabled={isLoading} onPress={create} />
        </>
      }
    >
      <View className="mb-4 flex-row items-center gap-3">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("common.back")}
          onPress={goBack}
          className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface"
        >
          <Icon name="back" />
        </Pressable>
        <Text accessibilityRole="header" className="flex-1 font-heading text-2xl text-ink">
          {t("newMatch.title")}
        </Text>
      </View>

      <View className="gap-3.5">
        <View className="flex-row items-center gap-3 rounded-2xl bg-ink px-4 py-3.5">
          <View className="h-12 w-12 items-center justify-center rounded-xl bg-brand">
            <Icon name="field" size={26} color="#b8e94a" />
          </View>
          <View className="flex-1">
            <Text className="font-body-bold text-base text-surface">
              {field.complex.name} · {field.name}
            </Text>
            <Text className="font-body text-sm text-[#c9d6cf]">
              {t(`shortDays.${dayName(day)}`)}, {formatDay(day)} · {bakuTime(hold.startsAt)}–
              {bakuTime(hold.endsAt)}
            </Text>
          </View>
          <View className="items-end">
            <Text className="font-body text-xs text-[#c9d6cf]">{t("newMatch.held")}</Text>
            <Text className="font-body-bold text-lg text-lime">{formatTimer(secondsLeft)}</Text>
          </View>
        </View>

        <View className="flex-row items-center justify-between gap-3 rounded-2xl border border-border bg-surface px-4 py-3">
          <View className="flex-1">
            <Text className="font-body-bold text-base text-ink">
              {field.format.replace("x", "×")} · {t("newMatch.players", { value: players })}
            </Text>
            <Text className="font-body text-xs text-text-secondary">
              {t("newMatch.payAtField", { price: formatPrice(hold.priceMinor, hold.priceMinor) })}
            </Text>
          </View>
          <Text className="max-w-[45%] text-right font-body-bold text-sm text-brand">
            {t("newMatch.perPlayer", { price: formatPrice(share, share) })}
          </Text>
        </View>

        <ConditionsForm value={conditions} onChange={setConditions} />

        <Note tone="info">{t("newMatch.note")}</Note>
      </View>
    </Screen>
  );
}

const getCode = (error: ReturnType<typeof useCreateMatchMutation>[1]["error"]) =>
  error && "data" in error ? (error.data as Problem | undefined)?.code : undefined;
