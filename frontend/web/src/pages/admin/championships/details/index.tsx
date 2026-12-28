import { useTranslation } from "react-i18next";
import { Navigate, useParams } from "react-router";
import { useGetChampionshipQuery } from "@/shared/api/championshipsApi";
import { formatDate } from "@/shared/lib/format";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Note } from "@/shared/ui/note";
import { PageHeader } from "@/shared/ui/page-header";
import { SmallButton } from "@/shared/ui/small-button";
import { ChampionshipStatus } from "../components/ChampionshipStatus";
import { getName } from "../getName";
import { ApplicationsTable } from "./components/ApplicationsTable";
import { GroupsPanel } from "./components/GroupsPanel";
import { StatusActions } from "./components/StatusActions";
import { ChampionshipTabs } from "./games/ChampionshipTabs";

export default function ChampionshipPage() {
  const { t, i18n } = useTranslation();
  const { id = "" } = useParams();
  const { data, isError, isFetching, refetch } = useGetChampionshipQuery(id);

  if (!data)
    return isError ? (
      <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
    ) : (
      <Loading />
    );

  const editUrl = `/admin/championships/${id}/edit`;
  if (data.status === "Draft")
    // Right after publishing the old answer still says "Draft".
    return isFetching ? <Loading /> : <Navigate to={editUrl} replace />;

  const { form, status } = data;
  const teams = t("admin.championships.teamsCount", {
    teams: data.teams,
    places: form.places,
  });

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        backTo="/admin/championships"
        title={getName(form.name, i18n.language) ?? ""}
        subtitle={
          status === "Registration" && form.registrationUntil
            ? `${t("admin.championships.registrationEnds", { date: formatDate(form.registrationUntil) })} · ${teams}`
            : teams
        }
      >
        <ChampionshipStatus status={status} />
        <SmallButton variant="outline" to={editUrl}>
          {t("admin.championships.details")}
        </SmallButton>
      </PageHeader>

      {data.cancelReason && (
        <Note tone="danger">
          {t("admin.championships.cancelReason")}: {data.cancelReason}
        </Note>
      )}

      <StatusActions championship={data} />
      {data.draw ? (
        <ChampionshipTabs championship={data} />
      ) : (
        <>
          <ApplicationsTable championship={data} />
          <GroupsPanel championship={data} />
        </>
      )}
    </div>
  );
}
