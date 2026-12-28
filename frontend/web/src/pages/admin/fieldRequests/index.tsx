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
  const newOnes = useGetFieldRequestsQuery("New");
  const archive = useGetFieldRequestsQuery("Archive");
  const [tab, setTab] = useState(0);

  const { data, currentData, isError, refetch } = tab === 0 ? newOnes : archive;

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.fieldRequests")}
        subtitle={t("admin.fieldRequests.subtitle")}
      />

      <Tabs
        labels={[
          `${t("admin.fieldRequests.new")} · ${newOnes.data?.total ?? "—"}`,
          t("admin.fieldRequests.archive"),
        ]}
        active={tab}
        onChange={setTab}
      />

      <Table
        columns={[...columns.map((c) => t(`admin.fieldRequests.${c}`)), ""]}
      >
        {data.items.map((request, index) => (
          <RequestRow
            key={request.id}
            request={request}
            isFirst={index === 0}
          />
        ))}
      </Table>

      {data.averageReviewHours !== null && (
        <Note>
          {t("admin.fieldRequests.reviewTime", {
            hours: Math.round(data.averageReviewHours),
          })}
        </Note>
      )}
    </div>
  );
}
