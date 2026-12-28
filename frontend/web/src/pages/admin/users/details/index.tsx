import { useTranslation } from "react-i18next";
import { useParams } from "react-router";
import { useGetUserQuery } from "@/shared/api/usersApi";
import { formatDate, formatNumber, formatRating, percent } from "@/shared/lib/format";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { StatCard } from "@/shared/ui/stat-card";
import { UserStatusBadge } from "../components/UserStatusBadge";
import { BlockForm } from "./components/BlockForm";
import { EventsTable } from "./components/EventsTable";
import { LoginPanel } from "./components/LoginPanel";
import { UnblockForm } from "./components/UnblockForm";

export default function UserPage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const { data: user, currentData, isError, refetch } = useGetUserQuery(id);

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!user) return <Loading />;

  const { player, history } = user;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        backTo="/admin/users"
        title={player?.name ?? t("admin.users.noProfile")}
        subtitle={`ID ${user.number} · ${user.phone} · ${t("admin.users.since", { date: formatDate(user.createdAt) })}`}
      >
        <UserStatusBadge status={user.status} until={user.block?.until} />
      </PageHeader>

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label={t("admin.users.rating")}
          value={formatRating(player, t("admin.users.newPlayer"))}
        />
        <StatCard
          label={t("admin.users.matches")}
          value={formatNumber(history.matches)}
        />
        <StatCard
          label={t("admin.users.noShows")}
          value={formatNumber(history.noShows)}
          note={
            history.noShows > 0
              ? `${percent(history.noShows, history.matches)}%`
              : ""
          }
          danger
        />
        <StatCard
          label={t("admin.users.complaints")}
          value={formatNumber(history.complaints)}
        />
      </div>

      <div className="grid items-start gap-4 xl:grid-cols-[minmax(0,1.62fr)_minmax(0,1fr)]">
        <div className="flex min-w-0 flex-col gap-4">
          <EventsTable events={history.events} />
          <LoginPanel user={user} />
        </div>
        {user.block ? <UnblockForm user={user} /> : <BlockForm user={user} />}
      </div>
    </div>
  );
}
