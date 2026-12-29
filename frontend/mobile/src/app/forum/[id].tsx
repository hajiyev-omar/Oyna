import { useFocusEffect, useLocalSearchParams } from "expo-router";
import { useCallback, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, FlatList, KeyboardAvoidingView, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useGetTopicInfiniteQuery, useSetLikeMutation, type Message } from "@/shared/api/forumApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { ComplaintSheet } from "@/shared/forum/ComplaintSheet";
import { MessageCard } from "@/shared/forum/MessageCard";
import { ReplyForm } from "@/shared/forum/ReplyForm";
import { useForumText } from "@/shared/forum/useForumText";
import { Button } from "@/shared/ui/Button";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function TopicScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  return user && <Topic id={id} userId={user.id} />;
}

// M-40
function Topic({ id, userId }: { id: string; userId: string }) {
  const { t } = useTranslation();
  const text = useForumText();
  const { top, bottom } = useSafeAreaInsets();
  const query = useGetTopicInfiniteQuery({ id, userId });
  const { data, error, refetch, fetchNextPage } = query;
  const [setLike, { isLoading: isLiking }] = useSetLikeMutation();
  const [quoted, setQuoted] = useState<Message>();
  const [complaintId, setComplaintId] = useState<string>();
  const list = useRef<FlatList<Message>>(null);
  // After a reply the list follows its end until the player scrolls it.
  const isScrollNeeded = useRef(false);

  const refresh = useCallback(() => {
    refetch();
  }, [refetch]);
  useFocusEffect(refresh);

  if (!data) return <LoadState error={error} onRetry={refresh} />;

  const topic = data.pages[0];
  const replies = data.pages.flatMap((page) => page.replies);
  const canWrite = !topic.isHidden && !topic.writingBannedUntil;

  async function like({ id: messageId, isLiked }: Message) {
    if (isLiking) return;
    const result = await setLike({ topic: { id, userId }, messageId, isLiked: !isLiked });
    // For example, the message is hidden now.
    if (result.error) refresh();
  }

  // The new reply is the last one, so the pages before it are needed too.
  async function showReply() {
    setQuoted(undefined);
    isScrollNeeded.current = true;
    let result = await refetch();
    while (result.hasNextPage && !result.isError) result = await fetchNextPage();
  }

  const card = (message: Message) => (
    <MessageCard
      message={message}
      onReply={canWrite ? () => setQuoted(message) : undefined}
      onLike={() => like(message)}
      onComplain={() => setComplaintId(message.id)}
    />
  );

  return (
    <KeyboardAvoidingView behavior="padding" className="flex-1 bg-background">
      <FlatList
        ref={list}
        className="flex-1"
        keyboardShouldPersistTaps="handled"
        contentContainerStyle={{ padding: 20, paddingTop: top + 16, paddingBottom: 16, gap: 10 }}
        data={replies}
        keyExtractor={(message) => message.id}
        renderItem={({ item }) => card(item)}
        // scrollToEnd does not count the rows that are not measured yet.
        onContentSizeChange={(_, height) => {
          if (isScrollNeeded.current) {
            list.current?.scrollToOffset({ offset: height, animated: false });
          }
        }}
        onScrollBeginDrag={() => {
          isScrollNeeded.current = false;
        }}
        onEndReached={() => {
          if (query.hasNextPage && !query.isFetching && !query.isError) fetchNextPage();
        }}
        refreshing={false}
        onRefresh={refresh}
        ListHeaderComponent={
          <>
            <ScreenHeader
              title={topic.title ?? t("forum.hiddenTopic")}
              subtitle={`${t(`forum.shortSections.${topic.section}`)} · ${t("forum.replyCount", { value: topic.replyCount })}`}
            />
            {card(topic.first)}
          </>
        }
        ListFooterComponent={
          error ? (
            <View className="gap-3">
              <ErrorText error={error} />
              <Button title={t("common.retry")} onPress={refresh} />
            </View>
          ) : query.isFetchingNextPage ? (
            <ActivityIndicator color="#187a41" className="py-6" />
          ) : undefined
        }
      />
      {!topic.isHidden && (
        <View
          className="gap-2 border-t border-border bg-surface px-5 pt-3"
          style={{ paddingBottom: Math.max(bottom, 16) }}
        >
          {topic.writingBannedUntil ? (
            <Note tone="danger" icon="lock">
              {text.bannedUntil(topic.writingBannedUntil)}
            </Note>
          ) : (
            <ReplyForm
              topicId={id}
              quoted={quoted}
              onCancelQuote={() => setQuoted(undefined)}
              onSent={showReply}
            />
          )}
        </View>
      )}
      {complaintId && (
        <ComplaintSheet
          topic={{ id, userId }}
          messageId={complaintId}
          onClose={() => setComplaintId(undefined)}
        />
      )}
    </KeyboardAvoidingView>
  );
}
