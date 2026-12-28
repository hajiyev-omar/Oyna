import { useTranslation } from "react-i18next";
import { useParams } from "react-router";
import { useGetDisputeQuery } from "@/shared/api/disputesApi";
import { formatDateTime } from "@/shared/lib/format";
import { InfoItem } from "@/shared/ui/info-item";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { Panel } from "@/shared/ui/panel";
import { DisputeStatus } from "../components/DisputeStatus";
import { Answers } from "./components/Answers";
import { DecisionForm } from "./components/DecisionForm";
import { EntriesTable } from "./components/EntriesTable";
import { PartyCard } from "./components/PartyCard";
import { PlayerPhoto } from "./components/PlayerPhoto";

export default function DisputePage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const { data: dispute, currentData, isError, refetch } = useGetDisputeQuery(id);

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!dispute) return <Loading />;

  const { kind, match, first, second, decision } = dispute;
  const isScore = kind === "Score";

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        backTo="/admin/disputes"
        title={`D-${dispute.number} · ${t(`admin.disputes.kinds.${kind}`)}`}
        subtitle={`${match.complexName} · ${formatDateTime(match.startsAt)} · ${match.format}`}
      >
        <DisputeStatus decision={decision?.decision ?? null} />
      </PageHeader>

      <div className="grid items-start gap-4 xl:grid-cols-[minmax(0,1.62fr)_minmax(0,1fr)]">
        <div className="flex min-w-0 flex-col gap-4">
          <div className="grid items-start gap-4 sm:grid-cols-2">
            <PartyCard
              title={t(
                isScore ? "admin.disputes.sides.A" : "admin.disputes.reporter",
              )}
              disputeId={id}
              party={first}
            />
            <PartyCard
              title={t(
                isScore ? "admin.disputes.sides.B" : "admin.disputes.suspect",
              )}
              disputeId={id}
              party={second}
            >
              {!isScore && second.player && (
                <PlayerPhoto playerId={second.player.id} />
              )}
            </PartyCard>
          </div>
          <Answers dispute={dispute} />
        </div>

        {decision ? (
          <Panel title={t("admin.disputes.decision")}>
            <div className="mt-2 flex flex-col gap-3">
              <InfoItem label={formatDateTime(decision.at)}>
                {t(`admin.disputes.decisions.${decision.decision}`)}
              </InfoItem>
              <p className="text-sm">{decision.reason}</p>
            </div>
          </Panel>
        ) : (
          <DecisionForm dispute={dispute} />
        )}
      </div>

      <EntriesTable dispute={dispute} />
    </div>
  );
}
