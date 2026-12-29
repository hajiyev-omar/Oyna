import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { Message } from "@/shared/api/forumApi";
import { openPlayer } from "@/shared/friends/PlayerLink";
import { Icon } from "@/shared/ui/Icon";
import { useForumText } from "./useForumText";

interface Props {
  message: Message;
  // Without it nobody can answer now.
  onReply?: () => void;
  onLike: () => void;
  onComplain: () => void;
}

export function MessageCard({ message, onReply, onLike, onComplain }: Props) {
  const { t } = useTranslation();
  const text = useForumText();
  const { author, quote, isLiked, hasComplained } = message;

  if (message.isHidden) {
    return (
      <View className="flex-row items-center gap-2.5 rounded-xl bg-surface-muted px-3.5 py-3">
        <Icon name="hidden" size={18} color="#4d5b54" />
        <Text className="flex-1 font-body text-sm text-text-secondary">{t("forum.hidden")}</Text>
      </View>
    );
  }

  const name = text.author(message);
  const details = [text.authorDetails(message), text.time(message.createdAt, true)];

  return (
    <View className="gap-2.5 rounded-2xl border border-border bg-surface px-4 pb-1 pt-3.5">
      <Pressable
        accessibilityRole={author ? "button" : undefined}
        disabled={!author}
        onPress={() => author && openPlayer(author)}
        className="flex-row items-center gap-2.5 active:opacity-80"
      >
        <View className="h-9 w-9 items-center justify-center rounded-full bg-surface-muted">
          <Text className="font-body-bold text-[13px] text-ink">{name.slice(0, 1)}</Text>
        </View>
        <View className="flex-1">
          <View className="flex-row items-center gap-1.5">
            <Text numberOfLines={1} className="shrink font-body-bold text-[15px] leading-5 text-ink">
              {name}
            </Text>
            {message.isTopicAuthor && (
              <View className="h-5 justify-center rounded-lg bg-surface-muted px-2.5">
                <Text className="font-body-bold text-xs text-text-secondary">
                  {t("forum.author")}
                </Text>
              </View>
            )}
          </View>
          <Text className="font-body text-xs text-text-secondary">
            {details.filter(Boolean).join(" · ")}
          </Text>
        </View>
      </Pressable>
      {quote && (
        <View className="border-l-2 border-brand pl-2.5">
          {!quote.isHidden && (
            <Text className="font-body-bold text-[13px] text-text-secondary">
              {quote.author ?? t("forum.deletedUser")}
            </Text>
          )}
          <Text numberOfLines={2} className="font-body text-[13px] text-text-secondary">
            {quote.isHidden ? t("forum.hidden") : quote.text}
          </Text>
        </View>
      )}
      <Text selectable className="font-body text-[15px] leading-[22px] text-ink">
        {message.text}
      </Text>
      <View className="-ml-2 flex-row items-center">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("forum.like")}: ${message.likes}`}
          accessibilityState={{ selected: isLiked }}
          onPress={onLike}
          className="h-11 min-w-11 flex-row items-center gap-1 px-2 active:opacity-80"
        >
          <Icon name="heart" size={18} color={isLiked ? "#187a41" : "#4d5b54"} />
          <Text
            className={`text-[13px] ${isLiked ? "font-body-bold text-brand" : "font-body text-text-secondary"}`}
          >
            {message.likes}
          </Text>
        </Pressable>
        {onReply && (
          <Pressable
            accessibilityRole="button"
            onPress={onReply}
            className="h-11 flex-row items-center gap-1 px-2 active:opacity-80"
          >
            <Icon name="reply" size={18} color="#187a41" />
            <Text className="font-body-bold text-[13px] text-brand">{t("forum.reply")}</Text>
          </Pressable>
        )}
        {!message.isMine && !message.isOfficial && (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={t(hasComplained ? "forum.complained" : "forum.complain")}
            disabled={hasComplained}
            onPress={onComplain}
            className="-mr-3 ml-auto h-11 w-11 items-center justify-center active:opacity-80"
          >
            <Icon name="flag" size={18} color={hasComplained ? "#8e3329" : "#4d5b54"} />
          </Pressable>
        )}
      </View>
    </View>
  );
}
