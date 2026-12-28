import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetGamesQuery } from "@/shared/api/gamesApi";
import type { Championship } from "@/shared/api/types";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Tabs } from "@/shared/ui/tabs";
import { ApplicationsTable } from "../components/ApplicationsTable";
import { GroupsPanel } from "../components/GroupsPanel";
import { PlayOff } from "./PlayOff";
import { Schedule } from "./Schedule";
import { Standings } from "./Standings";

// A league has no play-off, a play-off has no groups.
const tabsOf = {
  GroupsPlayOff: ["groups", "playOff", "schedule", "teams"],
  PlayOff: ["playOff", "schedule", "teams"],
  League: ["groups", "schedule", "teams"],
} as const;

// The page after the groups are formed
export function ChampionshipTabs({
  championship,
}: {
  championship: Championship;
}) {
  const { t } = useTranslation();
  const [active, setActive] = useState(0);
  const { data: games, isError, refetch } = useGetGamesQuery(championship.id);

  // The server books the time a moment later, so ask again until it answers.
  const isPending = games?.some((game) => game.pendingSlot) ?? false;
  useEffect(() => {
    if (!isPending) return;
    const timer = setInterval(refetch, 500);
    return () => clearInterval(timer);
  }, [isPending, refetch]);

  if (!games)
    return isError ? (
      <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
    ) : (
      <Loading />
    );

  const tabs = tabsOf[championship.form.system ?? "GroupsPlayOff"];
  const tab = tabs[active];

  return (
    <div className="flex flex-col gap-4">
      <Tabs
        labels={tabs.map((name) => t(`admin.championships.tabs.${name}`))}
        active={active}
        onChange={setActive}
      />
      {tab === "groups" && <Standings championship={championship} />}
      {tab === "playOff" && (
        <PlayOff championship={championship} games={games} />
      )}
      {tab === "schedule" && (
        <Schedule championship={championship} games={games} />
      )}
      {tab === "teams" && (
        <>
          <ApplicationsTable championship={championship} />
          <GroupsPanel championship={championship} />
        </>
      )}
    </div>
  );
}
