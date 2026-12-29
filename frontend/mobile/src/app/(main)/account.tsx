import { router, useFocusEffect } from "expo-router";
import { useCallback } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, ScrollView, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useGetChampionshipsInfiniteQuery } from "@/shared/api/championshipsApi";
import { useGetMyMatchesQuery, useGetPastMatchesInfiniteQuery } from "@/shared/api/matchesApi";
import { useGetMyRatingQuery, useGetProfileQuery } from "@/shared/api/profileApi";
import type { User } from "@/shared/api/types";
import { useAuth } from "@/shared/auth/authSlice";
import { formatChange, formatRating } from "@/shared/lib/format";
import { maskPhone } from "@/shared/lib/phone";
import { Menu, MenuRow } from "@/shared/profile/MenuRow";
import { Icon } from "@/shared/ui/Icon";
import { LoadState } from "@/shared/ui/LoadState";

export default function AccountScreen() {
  const { user } = useAuth();
  return user && <Account user={user} />;
}

// M-36
function Account({ user }: { user: User }) {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const { data: profile, error, refetch: refetchProfile } = useGetProfileQuery(user.id);
  const { data: rating, refetch: refetchRating } = useGetMyRatingQuery(user.id);
  const { data: matches, refetch: refetchMatches } = useGetMyMatchesQuery(user.id);
  const { data: past, refetch: refetchPast } = useGetPastMatchesInfiniteQuery(user.id);

  const { data: championships } = useGetChampionshipsInfiniteQuery({
    userId: user.id,
    tab: "Active",
    filter: "All",
  });

  // The rating and the matches change while this tab is in the background.
  useFocusEffect(
    useCallback(() => {
      refetchProfile();
      refetchRating();
      refetchMatches();
      refetchPast();
    }, [refetchProfile, refetchRating, refetchMatches, refetchPast]),
  );

  if (!profile) return <LoadState error={error} onRetry={refetchProfile} />;

  // Invitations, and played matches that need a score, a statement or an answer.
  const waiting =
    (matches?.invitations.length ?? 0) +
    (past?.pages.flatMap((page) => page.items).filter((match) => match.actionNeeded).length ?? 0);

  const openCount = championships?.pages[0].items.filter((item) => item.isOpen).length ?? 0;

  return (
    <ScrollView
      className="flex-1 bg-background"
      contentContainerStyle={{ padding: 20, paddingTop: top + 10 }}
    >
      <View className="min-h-11 flex-row items-center justify-between">
        <Text
          accessibilityRole="header"
          className="font-heading text-[32px] leading-[44px] text-ink"
        >
          {t("profile.title")}
        </Text>
        <Pressable
          accessibilityRole="button"
          accessibilityLabel={t("account.settings")}
          onPress={() => router.push("/settings")}
          className="h-11 w-11 items-center justify-center rounded-full border border-border bg-surface active:opacity-80"
        >
          <Icon name="settings" />
        </Pressable>
      </View>

      <View className="mt-3 gap-3.5">
        <View className="flex-row items-center gap-4">
          <View className="h-[72px] w-[72px] items-center justify-center rounded-full bg-ink">
            <Text className="font-body-bold text-[28px] leading-9 text-lime">
              {profile.name.slice(0, 1)}
            </Text>
          </View>
          <View className="flex-1 gap-0.5">
            <Text className="font-body-bold text-[22px] leading-7 text-ink">{profile.name}</Text>
            <Text className="font-body text-sm text-text-secondary">
              {t(`profile.positions.${profile.position}`)} · {profile.district}
            </Text>
          </View>
        </View>

        <View className="flex-row rounded-2xl bg-ink px-2 py-3.5">
          <Stat
            title={t("home.rating")}
            value={profile.rating === null ? t("home.newPlayer") : formatRating(profile.rating)}
          />
          <Stat
            title={t("account.place")}
            value={rating?.place ? formatRating(rating.place) : "—"}
          />
          <Stat title={t("account.month")} value={formatChange(rating?.monthChange)} />
        </View>

        <Menu>
          <MenuRow
            icon="ball"
            title={t("games.mine")}
            badge={waiting > 0 ? t("account.waiting", { value: waiting }) : undefined}
            onPress={() => router.navigate({ pathname: "/games", params: { mode: "mine" } })}
          />
          <MenuRow
            icon="invite"
            title={t("friends.title")}
            badge={
              profile.requestCount > 0
                ? t("account.waiting", { value: profile.requestCount })
                : undefined
            }
            value={String(profile.friendCount)}
            onPress={() => router.push("/friends")}
          />
          <MenuRow
            icon="trophy"
            title={t("championships.title")}
            badge={openCount > 0 ? t("championships.openCount", { value: openCount }) : undefined}
            onPress={() => router.push("/championships")}
          />
          <MenuRow
            icon="message"
            title={t("forum.title")}
            onPress={() => router.push("/forum")}
          />
          {user.roles.includes("Staff") && (
            <MenuRow
              icon="scan"
              title={t("scanner.title")}
              onPress={() => router.push("/scanner")}
            />
          )}
          <MenuRow isLast icon="phone" title={t("account.phone")} value={maskPhone(user.phone)} />
        </Menu>
      </View>
    </ScrollView>
  );
}

const Stat = ({ title, value }: { title: string; value: string }) => (
  <View className="flex-1 items-center gap-0.5">
    <Text className="font-heading text-2xl leading-8 text-lime">{value}</Text>
    <Text className="text-center font-body text-xs text-[#c9d6cf]">{title}</Text>
  </View>
);
