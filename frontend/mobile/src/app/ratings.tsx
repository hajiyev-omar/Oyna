import { useLocalSearchParams } from "expo-router";
import { useState, type ReactElement } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import { useGetProfileQuery } from "@/shared/api/profileApi";
import {
  useGetPlayerRatingInfiniteQuery,
  useGetTeamRatingInfiniteQuery,
} from "@/shared/api/ratingApi";
import { useAuth } from "@/shared/auth/authSlice";
import { openPlayer } from "@/shared/friends/PlayerLink";
import { districts } from "@/shared/lib/districts";
import { formatChange } from "@/shared/lib/format";
import { RatingList } from "@/shared/rating/RatingList";
import { openTeam } from "@/shared/teams/openTeam";
import { TeamLogo } from "@/shared/teams/TeamLogo";
import { Chip } from "@/shared/ui/Chip";
import { OptionList } from "@/shared/ui/OptionList";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Segments } from "@/shared/ui/Segments";

type Tab = "players" | "teams";

// M-35
export default function RatingsScreen() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const { tab: firstTab } = useLocalSearchParams<{ tab?: Tab }>();
  const [tab, setTab] = useState<Tab>(firstTab ?? "players");
  // undefined is all of Baku
  const [district, setDistrict] = useState<string>();
  const [isListOpen, setIsListOpen] = useState(false);
  const { data: profile } = useGetProfileQuery(user?.id ?? "", { skip: !user });

  if (!user) return null;

  const myDistrict = profile?.district;
  const isOther = !!district && district !== myDistrict;

  const header = (
    <View className="gap-3 pb-3">
      <View className="-mb-4">
        <ScreenHeader title={t("rating.title")} />
      </View>
      <Segments
        options={[
          { value: "players", title: t("rating.players") },
          { value: "teams", title: t("rating.teams") },
        ]}
        value={tab}
        onChange={setTab}
      />
      <View className="flex-row flex-wrap gap-2">
        <Chip
          title={t("rating.baku")}
          selected={!district}
          onPress={() => setDistrict(undefined)}
        />
        {myDistrict && (
          <Chip
            title={myDistrict}
            selected={district === myDistrict}
            onPress={() => setDistrict(myDistrict)}
          />
        )}
        <Chip
          icon="down"
          title={isOther ? district : t("rating.otherDistrict")}
          selected={isOther}
          onPress={() => setIsListOpen(true)}
        />
      </View>
    </View>
  );

  const Rating = tab === "players" ? PlayerRating : TeamRating;

  return (
    <>
      {/* A new list for every filter starts from the top. */}
      <Rating key={`${tab} ${district}`} userId={user.id} district={district} header={header} />
      <OptionList
        isOpen={isListOpen}
        options={districts}
        value={district ?? ""}
        getLabel={(option) => option}
        onChange={setDistrict}
        onClose={() => setIsListOpen(false)}
      />
    </>
  );
}

interface RatingProps {
  userId: string;
  district?: string;
  header: ReactElement;
}

function PlayerRating({ userId, district, header }: RatingProps) {
  const { t } = useTranslation();
  const query = useGetPlayerRatingInfiniteQuery(
    { userId, district },
    { refetchOnMountOrArgChange: true },
  );
  const pages = query.data?.pages;
  const me = pages?.[0].me;

  return (
    <RatingList
      header={header}
      rows={pages?.flatMap((page) => page.items)}
      avatar={(player) => <Letter name={player.name} />}
      details={(player) => `${t(`profile.positions.${player.position}`)} · ${player.district}`}
      onOpen={openPlayer}
      mine={
        me
          ? {
              ...me,
              title: t("rating.mine", { name: me.name }),
              avatar: <Letter isOnDark name={me.name} />,
              text:
                me.rating === null
                  ? t("rating.newPlayer")
                  : t("rating.month", { value: formatChange(me.monthChange) }),
            }
          : undefined
      }
      emptyText={t("rating.noPlayers")}
      hint={t("rating.hint")}
      error={query.error}
      isLoadingMore={query.isFetchingNextPage}
      onMore={() => {
        if (query.hasNextPage && !query.isFetching && !query.isError) query.fetchNextPage();
      }}
      onRetry={query.refetch}
    />
  );
}

function TeamRating({ userId, district, header }: RatingProps) {
  const { t } = useTranslation();
  const query = useGetTeamRatingInfiniteQuery(
    { userId, district },
    { refetchOnMountOrArgChange: true },
  );
  const pages = query.data?.pages;
  const mine = pages?.[0].mine;

  return (
    <RatingList
      header={header}
      rows={pages?.flatMap((page) => page.items)}
      avatar={(team) => <TeamLogo team={team} size={40} />}
      onOpen={openTeam}
      details={(team) =>
        [
          team.format.replace("x", "×"),
          team.district,
          t("newMatch.players", { value: team.memberCount }),
        ].join(" · ")
      }
      mine={
        mine
          ? {
              ...mine,
              title: t("rating.myTeam", { name: mine.name }),
              avatar: <TeamLogo team={mine} size={40} tone="brand" />,
              text: t("rating.month", { value: formatChange(mine.monthChange) }),
            }
          : undefined
      }
      emptyText={t("rating.noTeams")}
      error={query.error}
      isLoadingMore={query.isFetchingNextPage}
      onMore={() => {
        if (query.hasNextPage && !query.isFetching && !query.isError) query.fetchNextPage();
      }}
      onRetry={query.refetch}
    />
  );
}

const Letter = ({ name, isOnDark }: { name: string; isOnDark?: boolean }) => (
  <View
    className={`h-10 w-10 items-center justify-center rounded-full ${isOnDark ? "bg-night-surface" : "bg-surface-muted"}`}
  >
    <Text className={`font-body-bold text-[15px] ${isOnDark ? "text-surface" : "text-ink"}`}>
      {name.slice(0, 1)}
    </Text>
  </View>
);
