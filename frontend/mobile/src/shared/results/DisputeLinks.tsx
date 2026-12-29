import { router } from "expo-router";
import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { MatchResult, MyDispute } from "@/shared/api/resultsApi";
import { useDayLabel } from "@/shared/lib/useDayLabel";
import { Icon } from "@/shared/ui/Icon";

// The disputes of this player, and the links to open a new one.
export function DisputeLinks({ result }: { result: MatchResult }) {
  const { t } = useTranslation();
  const dayLabel = useDayLabel();
  const { disputes, disputeUntil, matchId, me } = result;

  const openForm = (kind: MyDispute["kind"]) =>
    router.push({ pathname: "/matches/[id]/dispute", params: { id: matchId, kind } });

  return (
    <>
      {disputes.map((dispute) => (
        <DisputeRow key={dispute.id} dispute={dispute} />
      ))}
      {me.canDisputeScore && (
        <Pressable
          accessibilityRole="button"
          onPress={() => openForm("Score")}
          className="min-h-11 justify-center active:opacity-80"
        >
          <Text className="font-body text-sm text-text-secondary">
            <Text className="font-body-bold text-brand underline">{t("dispute.link")}</Text>{" "}
            {disputeUntil && t("dispute.linkText", { time: dayLabel(disputeUntil) })}
          </Text>
        </Pressable>
      )}
      {me.canReportPlayer && (
        <Pressable
          accessibilityRole="button"
          onPress={() => openForm("Person")}
          className="min-h-11 justify-center active:opacity-80"
        >
          <Text className="font-body-bold text-sm text-brand underline">
            {t("dispute.reportLink")}
          </Text>
        </Pressable>
      )}
    </>
  );
}

function DisputeRow({ dispute }: { dispute: MyDispute }) {
  const { t } = useTranslation();
  const { id, kind, isDecided, needsStatement } = dispute;
  const status = needsStatement ? "needsText" : isDecided ? "decided" : "open";

  return (
    <Pressable
      accessibilityRole="button"
      onPress={() => router.push({ pathname: "/disputes/[id]", params: { id } })}
      className="flex-row items-center gap-3 rounded-2xl border border-border bg-surface px-4 py-3 active:opacity-80"
    >
      <View className="flex-1">
        <Text className="font-body-bold text-base text-ink">{t(`dispute.${kind}`)}</Text>
        <Text
          className={`font-body text-sm ${needsStatement ? "text-danger" : "text-text-secondary"}`}
        >
          {t(`dispute.${status}`)}
        </Text>
      </View>
      <Icon name="forward" size={20} color="#4d5b54" />
    </Pressable>
  );
}
