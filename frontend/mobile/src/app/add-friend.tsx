import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, Pressable, Text, View } from "react-native";
import {
  useAskFriendMutation,
  useSearchPlayersQuery,
  type PlayerCard,
} from "@/shared/api/friendsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PlayerLink } from "@/shared/friends/PlayerLink";
import { RequestButtons } from "@/shared/friends/RequestButtons";
import { useDebounced } from "@/shared/lib/useDebounced";
import { Button } from "@/shared/ui/Button";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { SearchInput } from "@/shared/ui/SearchInput";

// The server sends only the first players.
const MAX_RESULTS = 20;

export default function AddFriendScreen() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [text, setText] = useState("");
  const search = useDebounced(text.trim());
  const isShort = search.length < 2;
  const {
    currentData: players,
    error,
    isFetching,
    refetch,
  } = useSearchPlayersQuery(
    { search, userId: user?.id ?? "" },
    { skip: !user || isShort, refetchOnMountOrArgChange: true },
  );

  return (
    <Screen>
      <ScreenHeader title={t("friends.add")} />
      <View className="gap-3">
        <SearchInput
          autoFocus
          placeholder={t("friends.playerName")}
          maxLength={40}
          value={text}
          onChange={setText}
        />
        {isShort ? (
          <Text className="font-body text-sm text-text-secondary">{t("friends.searchHint")}</Text>
        ) : players ? (
          <>
            {players.length > 0 ? (
              <View className="rounded-2xl border border-border bg-surface px-4 py-1">
                {players.map((player, index) => (
                  <View
                    key={player.id}
                    className={index < players.length - 1 ? "border-b border-surface-muted" : ""}
                  >
                    <FoundPlayer player={player} />
                  </View>
                ))}
              </View>
            ) : (
              <Text className="font-body text-base text-text-secondary">
                {t("friends.notFound")}
              </Text>
            )}
            {players.length === MAX_RESULTS && (
              <Text className="font-body text-sm text-text-secondary">{t("friends.first")}</Text>
            )}
          </>
        ) : isFetching ? (
          <ActivityIndicator color="#187a41" className="py-6" />
        ) : (
          error && (
            <>
              <ErrorText error={error} />
              <Button title={t("common.retry")} onPress={refetch} />
            </>
          )
        )}
      </View>
    </Screen>
  );
}

function FoundPlayer({ player }: { player: PlayerCard }) {
  const { t } = useTranslation();
  const [ask, { isLoading, error }] = useAskFriendMutation();
  const { friendship } = player;

  return (
    <>
      <PlayerLink player={player}>
        {friendship === "RequestReceived" ? (
          <RequestButtons player={player} />
        ) : friendship === "None" ? (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={`${t("friends.ask")}: ${player.name}`}
            disabled={isLoading}
            onPress={() => ask(player.id)}
            className="h-11 justify-center rounded-xl bg-brand px-3 active:opacity-80 disabled:opacity-50"
          >
            <Text className="font-body-bold text-sm text-white">{t("friends.ask")}</Text>
          </Pressable>
        ) : (
          <View className="h-[26px] justify-center rounded-lg bg-brand-soft px-2.5">
            <Text className="font-body-bold text-xs text-brand-pressed">
              {t(`friends.states.${friendship}`)}
            </Text>
          </View>
        )}
      </PlayerLink>
      {error && (
        <View className="pb-2.5">
          <ErrorText error={error} />
        </View>
      )}
    </>
  );
}
