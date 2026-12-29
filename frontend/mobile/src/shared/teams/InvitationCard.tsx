import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import { useAnswerTeamInvitationMutation, type TeamInvitation } from "@/shared/api/teamsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatRating } from "@/shared/lib/format";
import { openTeam } from "./openTeam";
import { TeamLogo } from "./TeamLogo";

export function InvitationCard({ invitation }: { invitation: TeamInvitation }) {
  const { t } = useTranslation();
  const [answerInvitation, { isLoading, isSuccess, error }] = useAnswerTeamInvitationMutation();
  const { teamId, name, rating } = invitation;
  const team = { id: teamId, name, logoUpdatedAt: invitation.logoUpdatedAt };
  // After success the card goes away together with the new list.
  const isDisabled = isLoading || isSuccess;

  return (
    <View className="gap-3 rounded-2xl bg-warning-soft px-4 py-3.5">
      <Pressable
        accessibilityRole="button"
        onPress={() => openTeam(team)}
        className="flex-row items-center gap-3 active:opacity-80"
      >
        <TeamLogo team={team} size={44} tone="dark" />
        <View className="flex-1">
          <Text className="font-body-bold text-base text-ink">
            {t("teams.invitesYou", { name })}
          </Text>
          <Text className="font-body text-sm text-text-secondary">
            {rating === null ? t("teams.new") : `${t("home.rating")} ${formatRating(rating)}`} ·{" "}
            {t("newMatch.players", { value: invitation.memberCount })}
          </Text>
        </View>
      </Pressable>
      <ErrorText error={error} />
      <View className="flex-row gap-2">
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("requests.decline")}: ${name}`}
          disabled={isDisabled}
          onPress={() => answerInvitation({ teamId, answer: "decline" })}
          className="h-11 flex-1 items-center justify-center rounded-xl border-[1.5px] border-ink bg-surface active:opacity-80 disabled:opacity-50"
        >
          <Text className="font-body-bold text-sm text-ink">{t("requests.decline")}</Text>
        </Pressable>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={`${t("teams.join")}: ${name}`}
          disabled={isDisabled}
          onPress={() => answerInvitation({ teamId, answer: "accept" })}
          className="h-11 flex-1 items-center justify-center rounded-xl bg-brand active:opacity-80 disabled:opacity-50"
        >
          <Text className="font-body-bold text-sm text-white">{t("teams.join")}</Text>
        </Pressable>
      </View>
    </View>
  );
}
