import { router, useFocusEffect } from "expo-router";
import { useCallback } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, RefreshControl, ScrollView, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useGetMyTeamsQuery, type MyTeam } from "@/shared/api/teamsApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatRating } from "@/shared/lib/format";
import { InvitationCard } from "@/shared/teams/InvitationCard";
import { openTeam } from "@/shared/teams/openTeam";
import { RoleBadge } from "@/shared/teams/RoleBadge";
import { TeamLogo } from "@/shared/teams/TeamLogo";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";

export default function TeamsScreen() {
  const { user } = useAuth();
  return user && <Teams userId={user.id} />;
}

// M-29
function Teams({ userId }: { userId: string }) {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const { data, error, refetch } = useGetMyTeamsQuery(userId);

  // An invitation may have come while this tab was in the background.
  useFocusEffect(
    useCallback(() => {
      refetch();
    }, [refetch]),
  );

  if (!data) return <LoadState error={error} onRetry={refetch} />;

  const { invitations, teams } = data;

  return (
    <ScrollView
      className="flex-1 bg-background"
      contentContainerStyle={{ padding: 20, paddingTop: top + 10 }}
      refreshControl={<RefreshControl refreshing={false} onRefresh={() => void refetch()} />}
    >
      <View className="min-h-11 flex-row items-center justify-between">
        <Text
          accessibilityRole="header"
          className="font-heading text-[32px] leading-[44px] text-ink"
        >
          {t("tabs.teams")}
        </Text>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("teams.create")}
          onPress={() => router.push("/new-team")}
          className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
        >
          <Icon name="add" />
        </Pressable>
      </View>

      <View className="mt-3 gap-3">
        <ErrorText error={error} />
        {invitations.map((invitation) => (
          <InvitationCard key={invitation.teamId} invitation={invitation} />
        ))}

        <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
          {t("teams.mine")}
        </Text>
        {teams.map((team, index) =>
          index === 0 ? (
            <MainTeam key={team.id} team={team} />
          ) : (
            <OtherTeam key={team.id} team={team} />
          ),
        )}
        {teams.length === 0 && (
          <>
            <Text className="font-body text-base text-text-secondary">{t("teams.empty")}</Text>
            <Button
              variant="outline"
              icon="add"
              title={t("teams.create")}
              onPress={() => router.push("/new-team")}
            />
          </>
        )}

        <Pressable
          accessibilityRole="button"
          onPress={() => router.push("/ratings")}
          className="flex-row items-center gap-3 rounded-2xl border border-border bg-surface px-4 py-3.5 active:opacity-80"
        >
          <View className="h-11 w-11 items-center justify-center rounded-xl bg-brand-soft">
            <Icon name="chart" color="#187a41" />
          </View>
          <View className="flex-1">
            <Text className="font-body-bold text-base text-ink">{t("rating.title")}</Text>
            <Text className="font-body text-sm text-text-secondary">{t("teams.ratingHint")}</Text>
          </View>
          <Icon name="forward" size={20} color="#4d5b54" />
        </Pressable>
      </View>
    </ScrollView>
  );
}

function MainTeam({ team }: { team: MyTeam }) {
  const { t } = useTranslation();
  const details = [
    t("newMatch.players", { value: team.memberCount }),
    team.format.replace("x", "×"),
    team.district,
  ];

  return (
    <Pressable
      accessibilityRole="button"
      onPress={() => openTeam(team)}
      className="gap-3 rounded-2xl bg-ink p-4 active:opacity-80"
    >
      <View className="flex-row items-center gap-3">
        <TeamLogo team={team} size={52} tone="brand" />
        <View className="flex-1 gap-0.5">
          <View className="flex-row flex-wrap items-center gap-x-2 gap-y-1">
            <Text className="shrink font-body-bold text-lg leading-6 text-surface">
              {team.name}
            </Text>
            <RoleBadge isOnDark role={team.role} />
          </View>
          <Text className="font-body text-sm text-on-night">{details.join(" · ")}</Text>
        </View>
      </View>
      <View className="flex-row">
        <Stat
          title={t("home.rating")}
          value={team.rating === null ? t("teams.new") : formatRating(team.rating)}
        />
        <Stat title={t("teams.place")} value={team.place === null ? "—" : `#${team.place}`} />
        <Stat title={t("teams.matches")} value={String(team.matches)} />
      </View>
    </Pressable>
  );
}

const Stat = ({ title, value }: { title: string; value: string }) => (
  <View className="flex-1 items-center gap-0.5">
    <Text className="font-heading text-2xl leading-8 text-lime">{value}</Text>
    <Text className="text-center font-body text-xs text-on-night">{title}</Text>
  </View>
);

function OtherTeam({ team }: { team: MyTeam }) {
  const { t } = useTranslation();

  return (
    <Pressable
      accessibilityRole="button"
      onPress={() => openTeam(team)}
      className="flex-row items-center gap-3 rounded-2xl border border-border bg-surface px-4 py-3.5 active:opacity-80"
    >
      <TeamLogo team={team} size={48} />
      <View className="flex-1">
        <View className="flex-row flex-wrap items-center gap-x-2 gap-y-1">
          <Text className="shrink font-body-bold text-base text-ink">{team.name}</Text>
          <RoleBadge role={team.role} />
        </View>
        <Text className="font-body text-sm text-text-secondary">
          {team.rating === null
            ? t("teams.new")
            : `${t("home.rating")} ${formatRating(team.rating)}`}{" "}
          · {t("newMatch.players", { value: team.memberCount })}
        </Text>
      </View>
      <Icon name="forward" size={20} color="#4d5b54" />
    </Pressable>
  );
}
