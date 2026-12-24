import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetFieldRequestsQuery } from "@/shared/api/fieldRequestsApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Note } from "@/shared/ui/note";
import { PageHeader } from "@/shared/ui/page-header";
import { Table } from "@/shared/ui/table";
import { Tabs } from "@/shared/ui/tabs";
import { RequestRow } from "./components/RequestRow";

const columns = [
  "request",
  "company",
  "complex",
  "district",
  "sentAt",
  "documents",
] as const;

export default function FieldRequestsPage() {
  const { t } = useTranslation();
  const { data, isError, refetch } = useGetFieldRequestsQuery();
  const [tab, setTab] = useState(0);

  if (isError)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  const pending = data.filter((r) => r.status === "Pending");
  const newOnes = pending.filter((r) => r.kind === "New");
  const changes = pending.filter((r) => r.kind === "Change");
  const archive = data.filter((r) => r.status !== "Pending");
  const requests = [newOnes, changes, archive][tab];

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.fieldRequests")}
        subtitle={t("admin.fieldRequests.subtitle")}
      />

      <Tabs
        labels={[
          `${t("admin.fieldRequests.new")} · ${newOnes.length}`,
          `${t("admin.fieldRequests.changes")} · ${changes.length}`,
          t("admin.fieldRequests.archive"),
        ]}
        active={tab}
        onChange={setTab}
      />

      <Table
        columns={[...columns.map((c) => t(`admin.fieldRequests.${c}`)), ""]}
      >
        {requests.map((request, index) => (
          <RequestRow
            key={request.id}
            request={request}
            isFirst={index === 0}
          />
        ))}
      </Table>

      <Note>{t("admin.fieldRequests.reviewTime")}</Note>
    </div>
  );
}
