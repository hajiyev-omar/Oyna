import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetApplicationsQuery } from "@/shared/api/championshipsApi";
import type { Championship } from "@/shared/api/types";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Pagination } from "@/shared/ui/pagination";
import { Table } from "@/shared/ui/table";
import { ApplicationRow } from "./ApplicationRow";

const columns = ["team", "captain", "rating", "status"] as const;

export function ApplicationsTable({
  championship,
}: {
  championship: Championship;
}) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const { data, currentData, isError, refetch } = useGetApplicationsQuery({
    id: championship.id,
    page,
  });

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;
  if (data.items.length === 0)
    return (
      <p className="rounded-2xl border bg-surface p-6 text-sm text-text-secondary">
        {t("admin.championships.noApplications")}
      </p>
    );

  // Nothing can be decided after the groups are formed.
  const { status, draw } = championship;
  const canDecide = (status === "Registration" || status === "Closed") && !draw;

  return (
    <div className="flex flex-col gap-4">
      <Table
        columns={[
          ...columns.map((c) => t(`admin.championships.applications.${c}`)),
          "",
        ]}
      >
        {data.items.map((application) => (
          <ApplicationRow
            key={application.id}
            championshipId={championship.id}
            application={application}
            canDecide={canDecide}
          />
        ))}
      </Table>
      <Pagination
        page={page}
        pageCount={Math.ceil(data.total / data.pageSize)}
        onChange={setPage}
      />
    </div>
  );
}
