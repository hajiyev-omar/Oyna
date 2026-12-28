import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetDisputesQuery } from "@/shared/api/disputesApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { Pagination } from "@/shared/ui/pagination";
import { Table } from "@/shared/ui/table";
import { Tabs } from "@/shared/ui/tabs";
import { DisputeRow } from "./components/DisputeRow";

const columns = [
  "number",
  "kind",
  "match",
  "openedBy",
  "openedAt",
  "statusTitle",
] as const;
const tabs = ["Open", "Decided"] as const;

export default function DisputesPage() {
  const { t } = useTranslation();
  const [tab, setTab] = useState(0);
  const [page, setPage] = useState(1);
  const { data, currentData, isError, refetch } = useGetDisputesQuery({
    tab: tabs[tab],
    page,
  });

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.disputes")}
        subtitle={t("admin.disputes.subtitle")}
      />

      <Tabs
        labels={[
          `${t("admin.disputes.open")} · ${data.openCount}`,
          t("admin.disputes.decided"),
        ]}
        active={tab}
        onChange={(index) => {
          setTab(index);
          setPage(1);
        }}
      />

      {data.items.length === 0 ? (
        <p className="p-12 text-center text-text-secondary">
          {t("admin.disputes.empty")}
        </p>
      ) : (
        <Table
          columns={[...columns.map((c) => t(`admin.disputes.${c}`)), ""]}
        >
          {data.items.map((dispute) => (
            <DisputeRow key={dispute.id} dispute={dispute} />
          ))}
        </Table>
      )}

      <Pagination
        page={page}
        pageCount={Math.ceil(data.total / data.pageSize)}
        onChange={setPage}
      />
    </div>
  );
}
