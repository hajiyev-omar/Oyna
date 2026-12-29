import { router } from "expo-router";
import { useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Image, Pressable, Text, TextInput, View } from "react-native";
import {
  useAddDisputeFileMutation,
  useOpenDisputeMutation,
  useWriteStatementMutation,
  type Dispute,
  type Score,
} from "@/shared/api/resultsApi";
import type { Problem } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { isVideo, useDisputeFiles } from "./useDisputeFiles";

const MIN_TEXT = 3;

interface Props {
  matchId: string;
  title: string;
  subtitle?: string;
  // Without it the form opens a new dispute about the score or the player.
  dispute?: Dispute;
  score?: Score;
  playerId?: string;
  isReady: boolean;
  children: ReactNode;
}

// "What happened?" with photos and a video. The files can be sent only when the dispute exists.
export function StatementForm(props: Props) {
  const { t } = useTranslation();
  const { matchId, title, subtitle, score, playerId, isReady, children } = props;
  const [created, setCreated] = useState<Dispute>();
  const dispute = props.dispute ?? created;
  const [text, setText] = useState(dispute?.text ?? "");
  const [savedText, setSavedText] = useState(dispute?.text);
  const [isSending, setIsSending] = useState(false);
  const [openDispute, opening] = useOpenDisputeMutation();
  const [writeStatement, writing] = useWriteStatementMutation();
  const [addFile, adding] = useAddDisputeFileMutation();
  const { files, error: fileError, add, remove } = useDisputeFiles(dispute?.files ?? []);

  const statement = text.trim();
  const isChanged = statement !== savedText || files.length > 0;

  async function saveText() {
    if (!dispute) return (await openDispute({ matchId, text: statement, score, playerId })).data;
    if (statement === savedText) return dispute;
    return (await writeStatement({ id: dispute.id, text: statement })).data;
  }

  // Returns the id of the dispute when everything is sent.
  async function sendAll() {
    const saved = await saveText();
    if (!saved) return undefined;
    // After this a lost file does not open the dispute again.
    if (!props.dispute) setCreated(saved);
    setSavedText(statement);

    for (const asset of files) {
      const { error } = await addFile({ id: saved.id, asset });
      if (error) return undefined;
      remove(asset);
    }
    return saved.id;
  }

  async function send() {
    setIsSending(true);
    const id = await sendAll();
    setIsSending(false);
    // The way back from the dispute is the screen that was before the form.
    if (id && props.dispute && router.canGoBack()) router.back();
    else if (id) router.replace({ pathname: "/disputes/[id]", params: { id } });
  }

  const openError = opening.error;
  const code =
    openError && "status" in openError ? (openError.data as Problem | undefined)?.code : undefined;

  return (
    <Screen
      footer={
        <Button
          title={t(isSending ? "dispute.sending" : props.dispute ? "dispute.save" : "dispute.send")}
          disabled={!isReady || statement.length < MIN_TEXT || !isChanged || isSending}
          onPress={send}
        />
      }
    >
      <ScreenHeader title={title} subtitle={subtitle} />
      <View className="gap-3">
        {/* What the dispute is about cannot be changed after it is sent. */}
        <View className="gap-3" pointerEvents={created || isSending ? "none" : "auto"}>
          {children}
        </View>
        <View className="gap-1.5">
          <Text className="font-body-bold text-sm text-ink">{t("dispute.whatHappened")}</Text>
          <TextInput
            accessibilityLabel={t("dispute.whatHappened")}
            multiline
            maxLength={1000}
            textAlignVertical="top"
            editable={!isSending}
            placeholder={t("dispute.placeholder")}
            placeholderTextColor="#4d5b54"
            value={text}
            onChangeText={setText}
            className="h-[120px] rounded-xl border border-input-strong bg-surface px-3.5 py-3 font-body text-[16px] leading-[22px] text-ink"
          />
        </View>

        {dispute?.files.map((file, index) => {
          const video = file.contentType.startsWith("video/");
          return (
            <View key={file.id} className="flex-row items-center gap-3">
              <Icon name={video ? "video" : "image"} size={20} color="#187a41" />
              <Text className="flex-1 font-body text-sm text-text-secondary">
                {index + 1}. {t(video ? "dispute.video" : "dispute.photo")} ·{" "}
                {megabytes(file.sizeBytes)} · {t("dispute.sent")}
              </Text>
              <Icon name="check" size={20} color="#187a41" />
            </View>
          );
        })}
        {files.map((file) => {
          const video = isVideo(file);
          const name = file.fileName ?? t(video ? "dispute.video" : "dispute.photo");
          return (
            <View
              key={file.uri}
              className="flex-row items-center gap-3 rounded-xl border border-border bg-surface py-1.5 pl-1.5 pr-1"
            >
              {video ? (
                <View className="h-11 w-11 items-center justify-center rounded-lg bg-brand-soft">
                  <Icon name="video" size={20} color="#187a41" />
                </View>
              ) : (
                <Image
                  accessibilityIgnoresInvertColors
                  source={{ uri: file.uri }}
                  className="h-11 w-11 rounded-lg"
                />
              )}
              <Text numberOfLines={1} className="flex-1 font-body text-sm text-ink">
                {name}
                {file.fileSize ? ` · ${megabytes(file.fileSize)}` : ""}
              </Text>
              <Pressable
                accessibilityRole="button"
                accessibilityLabel={t("dispute.remove", { name })}
                disabled={isSending}
                onPress={() => remove(file)}
                className="h-11 w-11 items-center justify-center active:opacity-80 disabled:opacity-40"
              >
                <Icon name="close" size={20} color="#4d5b54" />
              </Pressable>
            </View>
          );
        })}
        <Pressable
          accessibilityRole="button"
          disabled={isSending}
          onPress={add}
          className="h-12 flex-row items-center justify-center gap-2 rounded-xl border-[1.5px] border-ink bg-surface px-4 active:opacity-80 disabled:opacity-50"
        >
          <Icon name="upload" size={20} />
          <Text className="font-body-bold text-sm text-ink">{t("dispute.addFiles")}</Text>
        </Pressable>
        <Text className="font-body text-xs text-text-secondary">{t("dispute.limits")}</Text>

        {fileError && (
          <Text accessibilityRole="alert" className="font-body-bold text-sm text-danger">
            {t(`errors.Matches.${fileError}`)}
          </Text>
        )}
        {code === "Matches.PlayerNotInMatch" ? (
          <Text accessibilityRole="alert" className="font-body-bold text-sm text-danger">
            {t("dispute.notEntered")}
          </Text>
        ) : (
          <ErrorText error={openError ?? writing.error} />
        )}
        {!isSending && adding.error && files.length > 0 && (
          <>
            <Note tone="warning">{t("dispute.fileFailed")}</Note>
            <ErrorText error={adding.error} />
          </>
        )}
        <Note tone="neutral">{t("dispute.hint")}</Note>
      </View>
    </Screen>
  );
}

// 1572864 → "1.5 MB"
const megabytes = (bytes: number) => `${Math.max(bytes / 1024 / 1024, 0.1).toFixed(1)} MB`;
