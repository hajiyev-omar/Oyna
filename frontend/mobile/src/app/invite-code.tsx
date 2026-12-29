import { uuid } from "expo";
import { router } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, Text, TextInput, View } from "react-native";
import { useGetInviteQuery, useJoinByInviteMutation, type Invite } from "@/shared/api/matchesApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

// "OYN-7K2Q9M", "7k2q9m" or the whole link → "OYN-7K2Q9M"
function parseCode(text: string) {
  const code = text
    .trim()
    .split("/")
    .pop()!
    .toUpperCase()
    .replace(/^OYN-?/, "");
  return /^[A-Z0-9]{6}$/.test(code) ? `OYN-${code}` : null;
}

export default function InviteCodeScreen() {
  const { t } = useTranslation();
  const [text, setText] = useState("");
  const [requestId, setRequestId] = useState(() => uuid.v4());
  const code = parseCode(text);
  const invite = useGetInviteQuery(code ?? "", { skip: !code, refetchOnMountOrArgChange: true });
  const [join, joining] = useJoinByInviteMutation();

  const match = code ? invite.currentData : undefined;
  const isFull = !!match && match.takenSeats >= match.capacity;
  const canJoin = match?.status === "Active" && !isFull;

  function changeText(value: string) {
    setText(value);
    // Another code is another request.
    setRequestId(uuid.v4());
    joining.reset();
  }

  async function submit(code: string) {
    const { data } = await join({ code, requestId });
    if (!data) return;
    // From the lobby the player goes back to the games, not to this form.
    router.dismissTo("/games");
    router.push({ pathname: "/matches/[id]", params: { id: data.matchId } });
  }

  return (
    <Screen
      footer={
        <>
          <ErrorText error={joining.error} />
          <Button
            title={t("inviteCode.join")}
            disabled={!code || !canJoin || joining.isLoading}
            onPress={() => code && submit(code)}
          />
        </>
      }
    >
      <ScreenHeader title={t("inviteCode.title")} />
      <View className="gap-3.5">
        <Text className="font-body text-base text-text-secondary">{t("inviteCode.text")}</Text>
        <TextInput
          accessibilityLabel={t("inviteCode.title")}
          placeholder="OYN-7K2Q9M"
          placeholderTextColor="#4d5b54"
          autoCapitalize="characters"
          autoCorrect={false}
          autoFocus
          maxLength={100}
          value={text}
          onChangeText={changeText}
          className="h-[52px] rounded-xl border border-input-strong bg-surface px-3.5 font-body-bold text-[18px] text-ink"
        />
        {code && invite.isFetching && !match && <ActivityIndicator color="#187a41" />}
        {code && invite.isError && <ErrorText error={invite.error} />}
        {match && (
          <>
            <InviteCard invite={match} />
            {match.status !== "Active" ? (
              <Note tone="neutral">{t("errors.Matches.NotActive")}</Note>
            ) : isFull ? (
              <Note tone="neutral">{t("errors.Matches.MatchFull")}</Note>
            ) : (
              <Note tone="info">{t("inviteCode.note")}</Note>
            )}
          </>
        )}
      </View>
    </Screen>
  );
}

function InviteCard({ invite }: { invite: Invite }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { field } = invite;

  return (
    <View className="gap-2 rounded-2xl bg-ink p-4">
      <Text className="font-body text-sm text-[#c9d6cf]">
        {t("inviteCode.from", { name: invite.captainName })}
      </Text>
      <Text className="font-heading text-[28px] leading-9 text-surface">
        {dayLabel(invite.startsAt)}
      </Text>
      <View className="flex-row items-center gap-2">
        <Icon name="location" size={18} color="#b8e94a" />
        <Text className="flex-1 font-body text-sm text-surface">
          {field.complexName} · {field.name} · {field.format.replace("x", "×")}
        </Text>
      </View>
      <View className="h-7 justify-center self-start rounded-full bg-lime px-3">
        <Text className="font-body-bold text-sm text-ink">
          {t("lobby.joined")}: {invite.takenSeats} / {invite.capacity}
        </Text>
      </View>
    </View>
  );
}
