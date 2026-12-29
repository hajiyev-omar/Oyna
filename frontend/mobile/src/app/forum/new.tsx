import { uuid } from "expo";
import { router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, TextInput, View } from "react-native";
import {
  sections,
  useCreateTopicMutation,
  useGetForumQuery,
  useGetReviewComplexesQuery,
  type ReviewComplex,
  type Section,
} from "@/shared/api/forumApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { useForumText } from "@/shared/forum/useForumText";
import { Field } from "@/shared/profile/ProfileFields";
import { Button } from "@/shared/ui/Button";
import { Chip } from "@/shared/ui/Chip";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Select } from "@/shared/ui/Select";

const MIN_TITLE = 5;

export default function NewTopicScreen() {
  const { user } = useAuth();
  const userId = user?.id ?? "";
  const options = { skip: !user, refetchOnMountOrArgChange: true };
  const forum = useGetForumQuery(userId, options);
  const complexes = useGetReviewComplexesQuery(userId, options);

  if (!forum.data || !complexes.data) {
    return (
      <LoadState
        error={forum.error ?? complexes.error}
        onRetry={() => {
          forum.refetch();
          complexes.refetch();
        }}
      />
    );
  }
  return (
    <TopicForm complexes={complexes.data.items} bannedUntil={forum.data.writingBannedUntil} />
  );
}

interface Props {
  complexes: ReviewComplex[];
  bannedUntil: string | null;
}

// M-41
function TopicForm({ complexes, bannedUntil }: Props) {
  const { t } = useTranslation();
  const forumText = useForumText();
  const params = useLocalSearchParams<{ section?: Section }>();
  const [section, setSection] = useState<Section>(params.section ?? "Reviews");
  const [complexId, setComplexId] = useState("");
  const [title, setTitle] = useState("");
  const [text, setText] = useState("");
  // One id for the form: a repeat after a lost answer does not create a second topic.
  const [requestId] = useState(() => uuid.v4());
  const [createTopic, { isLoading, error }] = useCreateTopicMutation();

  const isReview = section === "Reviews";
  const complex = complexes.find((item) => item.id === complexId);
  const isNotPlayed = !!complex && !complex.canReview;
  const isReady =
    !bannedUntil &&
    title.trim().length >= MIN_TITLE &&
    text.trim().length > 0 &&
    (!isReview || !!complex?.canReview);

  async function publish() {
    const { data } = await createTopic({
      requestId,
      section,
      complexId: isReview ? complexId : null,
      title: title.trim(),
      text: text.trim(),
    });
    if (data) router.replace({ pathname: "/forum/[id]", params: { id: data.id } });
  }

  return (
    <Screen
      footer={
        <Button title={t("forum.publish")} disabled={!isReady || isLoading} onPress={publish} />
      }
    >
      <ScreenHeader title={t("forum.newTopic")} />
      <View className="gap-4">
        {bannedUntil && (
          <Note tone="danger" icon="lock">
            {forumText.bannedUntil(bannedUntil)}
          </Note>
        )}
        <Field label={t("forum.section")}>
          <View className="flex-row flex-wrap gap-2">
            {sections.map((item) => (
              <Chip
                key={item}
                title={t(`forum.shortSections.${item}`)}
                selected={item === section}
                onPress={() => setSection(item)}
              />
            ))}
          </View>
        </Field>
        {isReview && (
          <Field label={t("forum.complex")}>
            <Select
              label={t("forum.complex")}
              placeholder={t("forum.complexPlaceholder")}
              options={complexes.map((item) => item.id)}
              value={complexId}
              getLabel={(id) => complexes.find((item) => item.id === id)?.name ?? ""}
              isInvalid={isNotPlayed}
              onChange={setComplexId}
            />
            {isNotPlayed && (
              <Text accessibilityRole="alert" className="font-body text-xs text-danger">
                {t("forum.notPlayed")}
              </Text>
            )}
          </Field>
        )}
        <Field label={t("forum.topicTitle")}>
          <TextInput
            accessibilityLabel={t("forum.topicTitle")}
            maxLength={100}
            placeholder={t("forum.titlePlaceholder")}
            placeholderTextColor="#4d5b54"
            value={title}
            onChangeText={setTitle}
            className="h-[52px] rounded-xl border border-border bg-surface px-3.5 font-body text-[16px] text-ink"
          />
        </Field>
        <Field label={t("forum.text")}>
          <TextInput
            accessibilityLabel={t("forum.text")}
            multiline
            maxLength={2000}
            textAlignVertical="top"
            value={text}
            onChangeText={setText}
            className="h-[146px] rounded-xl border border-border bg-surface px-3.5 py-3 font-body text-[16px] leading-6 text-ink"
          />
        </Field>
        <Text className="font-body text-xs text-text-secondary">{t("forum.rules")}</Text>
        <ErrorText error={error} />
      </View>
    </Screen>
  );
}
