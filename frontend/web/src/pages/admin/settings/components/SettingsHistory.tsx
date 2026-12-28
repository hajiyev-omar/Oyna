import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useGetSettingsHistoryQuery } from "@/shared/api/settingsApi";
import { formatDateTime } from "@/shared/lib/format";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Pagination } from "@/shared/ui/pagination";
import { Table } from "@/shared/ui/table";

export function SettingsHistory() {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const { data, currentData, isError, refetch } = useGetSettingsHistoryQuery(page);

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;
  if (data.items.length === 0)
    return (
      <p className="rounded-2xl border bg-surface p-6 text-sm text-text-secondary">
        {t("admin.settings.noHistory")}
      </p>
    );

  return (
    <div className="flex flex-col gap-4">
      <Table
        columns={[
          t("admin.settings.date"),
          t("admin.settings.change"),
          t("admin.settings.changedBy"),
        ]}
      >
        {data.items.map((item) => (
          <tr key={item.version}>
            <td>{formatDateTime(item.changedAt)}</td>
            <td>
              {item.changes.map(({ setting, oldValue, newValue }) => (
                <p key={setting}>
                  {t(`admin.settings.names.${setting}`)}: {oldValue} →{" "}
                  {newValue}
                </p>
              ))}
            </td>
            <td>
              <Link
                to={`/admin/users/${item.changedBy}`}
                className="font-semibold text-brand-pressed"
              >
                {t("admin.settings.openAdmin")}
              </Link>
            </td>
          </tr>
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
