import { router, useFocusEffect } from "expo-router";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, Pressable, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useGetFriendRequestsQuery, useGetFriendsInfiniteQuery } from "@/shared/api/friendsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { PlayerLink } from "@/shared/friends/PlayerLink";
import { RequestButtons } from "@/shared/friends/RequestButtons";
import { useDebounced } from "@/shared/lib/useDebounced";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { SearchInput } from "@/shared/ui/SearchInput";

// M-10
export default function FriendsScreen() {
  const { user } = useAuth();
  return user && <Friends userId={user.id} />;
}

function Friends({ userId }: { userId: string }) {
  const { t } = useTranslation();
  const { top, bottom } = useSafeAreaInsets();
  const [text, setText] = useState("");
  const typed = useDebounced(text.trim());
  // The server does not search by one letter.
  const search = typed.length > 1 ? typed : undefined;

  const requests = useGetFriendRequestsQuery(userId);
  const friends = useGetFriendsInfiniteQuery({ userId, search });
  // Not the friends of the search before.
  const pages = friends.currentData?.pages;
  const items = pages?.flatMap((page) => page.items) ?? [];

  // Somebody may have sent a request while this screen was in the background.
  const { refetch: refetchRequests } = requests;
  const { refetch: refetchFriends } = friends;
  const refresh = useCallback(() => {
    refetchRequests();
    refetchFriends();
  }, [refetchRequests, refetchFriends]);
  useFocusEffect(refresh);

  const waiting = search ? [] : (requests.data?.items ?? []);
  const error = friends.error ?? requests.error;

  return (
    <FlatList
      className="flex-1 bg-background"
      contentContainerStyle={{ padding: 20, paddingTop: top + 16, paddingBottom: bottom + 16 }}
      keyboardShouldPersistTaps="handled"
      data={items}
      keyExtractor={(friend) => friend.id}
      renderItem={({ item, index }) => {
        const isFirst = index === 0;
        const isLast = index === items.length - 1;
        return (
          <View
            className={`border-x border-border bg-surface px-4 ${isFirst ? "rounded-t-2xl border-t pt-1" : ""} ${isLast ? "rounded-b-2xl border-b pb-1" : ""}`}
          >
            <View className={isLast ? "" : "border-b border-surface-muted"}>
              <PlayerLink player={item}>
                <Icon name="forward" size={20} color="#4d5b54" />
              </PlayerLink>
            </View>
          </View>
        );
      }}
      onEndReached={() => {
        if (friends.hasNextPage && !friends.isFetching && !friends.isError) friends.fetchNextPage();
      }}
      refreshing={false}
      onRefresh={refresh}
      ListHeaderComponent={
        <View className="gap-3 pb-3">
          <View className="-mb-4">
            <ScreenHeader title={t("friends.title")}>
              <Pressable
                accessibilityRole="button"
                accessibilityLabel={t("friends.add")}
                onPress={() => router.push("/add-friend")}
                className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
              >
                <Icon name="invite" />
              </Pressable>
            </ScreenHeader>
          </View>
          <SearchInput
            placeholder={t("friends.search")}
            maxLength={40}
            value={text}
            onChange={setText}
          />
          {waiting.length > 0 && (
            <>
              <Title>{`${t("friends.requests")} · ${requests.data?.total}`}</Title>
              <View className="rounded-2xl border border-border bg-surface px-4 py-1">
                {waiting.map((player, index) => (
                  <View
                    key={player.id}
                    className={index < waiting.length - 1 ? "border-b border-surface-muted" : ""}
                  >
                    <PlayerLink player={player}>
                      <RequestButtons player={player} />
                    </PlayerLink>
                  </View>
                ))}
              </View>
            </>
          )}
          {pages && <Title>{`${t("friends.title")} · ${pages[0].total}`}</Title>}
        </View>
      }
      ListEmptyComponent={
        pages ? (
          <View className="gap-4">
            <Text className="font-body text-base text-text-secondary">
              {t(search ? "friends.notFound" : "friends.empty")}
            </Text>
            <Button
              variant="outline"
              icon="invite"
              title={t("friends.add")}
              onPress={() => router.push("/add-friend")}
            />
          </View>
        ) : undefined
      }
      ListFooterComponent={
        error ? (
          <View className="gap-3 pt-3">
            <ErrorText error={error} />
            <Button title={t("common.retry")} onPress={refresh} />
          </View>
        ) : !pages || friends.isFetchingNextPage ? (
          <ActivityIndicator color="#187a41" className="py-6" />
        ) : undefined
      }
    />
  );
}

const Title = ({ children }: { children: string }) => (
  <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
    {children}
  </Text>
);
