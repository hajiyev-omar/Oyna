import { uuid } from "expo";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, Text, TextInput, View } from "react-native";
import { useSendReplyMutation, type Message } from "@/shared/api/forumApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Icon } from "@/shared/ui/Icon";
import { useForumText } from "./useForumText";

interface Props {
  topicId: string;
  quoted?: Message;
  onCancelQuote: () => void;
  onSent: () => void;
}

export function ReplyForm({ topicId, quoted, onCancelQuote, onSent }: Props) {
  const { t } = useTranslation();
  const text = useForumText();
  const [draft, setDraft] = useState("");
  // What was sent the last time: a repeat of the same after a lost answer has the same id.
  const [sent, setSent] = useState<{ requestId: string; text: string; quotedId: string | null }>();
  const [sendReply, { isLoading, error, reset }] = useSendReplyMutation();
  const isDisabled = !draft.trim() || isLoading;

  async function send() {
    const reply = { text: draft.trim(), quotedId: quoted?.id ?? null };
    const isRepeat = sent?.text === reply.text && sent.quotedId === reply.quotedId;
    const request = isRepeat ? sent : { ...reply, requestId: uuid.v4() };
    setSent(request);

    const { data } = await sendReply({ topicId, ...request });
    if (!data) return;
    setSent(undefined);
    setDraft("");
    onSent();
  }

  return (
    <>
      <ErrorText error={error} />
      {quoted && (
        <View className="flex-row items-center gap-2">
          <View className="flex-1 border-l-2 border-brand pl-2.5">
            <Text className="font-body-bold text-[13px] text-text-secondary">
              {text.author(quoted)}
            </Text>
            <Text numberOfLines={1} className="font-body text-[13px] text-text-secondary">
              {quoted.text}
            </Text>
          </View>
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={t("forum.cancelQuote")}
            onPress={onCancelQuote}
            className="h-11 w-11 items-center justify-center active:opacity-80"
          >
            <Icon name="close" size={20} color="#4d5b54" />
          </Pressable>
        </View>
      )}
      <View className="flex-row items-end gap-2">
        <TextInput
          accessibilityLabel={t("forum.replyPlaceholder")}
          multiline
          maxLength={2000}
          placeholder={t("forum.replyPlaceholder")}
          placeholderTextColor="#4d5b54"
          editable={!isLoading}
          value={draft}
          onChangeText={(value) => {
            setDraft(value);
            if (error) reset();
          }}
          className="max-h-32 min-h-12 flex-1 rounded-xl border border-border bg-background px-3.5 py-3 font-body text-[16px] text-ink"
        />
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("forum.send")}
          disabled={isDisabled}
          onPress={send}
          className="h-12 w-12 items-center justify-center rounded-xl bg-ink active:opacity-80 disabled:opacity-50"
        >
          <Icon name="forward" color="#b8e94a" />
        </Pressable>
      </View>
    </>
  );
}
