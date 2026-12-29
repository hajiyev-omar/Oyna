import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, TextInput, View } from "react-native";
import { reasons, useComplainMutation, type Reason } from "@/shared/api/forumApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Button } from "@/shared/ui/Button";
import { Chip } from "@/shared/ui/Chip";
import { Sheet } from "@/shared/ui/Sheet";

const MIN_COMMENT = 3;

interface Props {
  topic: { id: string; userId: string };
  messageId: string;
  onClose: () => void;
}

export function ComplaintSheet({ topic, messageId, onClose }: Props) {
  const { t } = useTranslation();
  const [reason, setReason] = useState<Reason>();
  const [comment, setComment] = useState("");
  const [complain, { isLoading, error }] = useComplainMutation();

  const text = comment.trim();
  // Only "Other" needs an explanation.
  const isReady = text.length >= MIN_COMMENT || (text.length === 0 && reason !== "Other");

  async function send() {
    if (!reason) return;
    const result = await complain({ topic, messageId, reason, comment: text || null });
    if (!result.error) onClose();
  }

  return (
    <Sheet isOpen onClose={onClose}>
      <View className="gap-3 pb-1">
        <Text className="font-body-bold text-lg leading-6 text-ink">
          {t("forum.complainTitle")}
        </Text>
        <View className="flex-row flex-wrap gap-2">
          {reasons.map((item) => (
            <Chip
              key={item}
              title={t(`forum.reasons.${item}`)}
              selected={item === reason}
              onPress={() => setReason(item)}
            />
          ))}
        </View>
        <TextInput
          accessibilityLabel={t("forum.comment")}
          multiline
          maxLength={300}
          placeholder={t(reason === "Other" ? "forum.commentNeeded" : "forum.comment")}
          placeholderTextColor="#4d5b54"
          textAlignVertical="top"
          value={comment}
          onChangeText={setComment}
          className="h-24 rounded-xl border border-border bg-surface px-3.5 py-3 font-body text-[16px] text-ink"
        />
        <ErrorText error={error} />
        <Button
          title={t("forum.sendComplaint")}
          disabled={!reason || !isReady || isLoading}
          onPress={send}
        />
      </View>
    </Sheet>
  );
}
