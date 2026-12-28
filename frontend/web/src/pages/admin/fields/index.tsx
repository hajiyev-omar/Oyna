import { Search } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetComplexesQuery } from "@/shared/api/complexesApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { Table } from "@/shared/ui/table";
import { Tabs } from "@/shared/ui/tabs";
import { ComplexRow } from "./components/ComplexRow";

const columns = ["complex", "owner", "fields", "statusTitle"] as const;
const statuses = [undefined, "Active", "Hidden"] as const;

export default function FieldsPage() {
  const { t } = useTranslation();
  const [search, setSearch] = useState("");
  const [tab, setTab] = useState(0);
  const { data, isError, refetch } = useGetComplexesQuery({
    search: search.trim() || undefined,
    status: statuses[tab],
  });

  if (isError)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.fields")}
        subtitle={t("admin.fields.subtitle", {
          complexes: data.total,
          fields: data.fieldTotal,
        })}
      />

      <div className="grid gap-4 lg:grid-cols-[1fr_320px]">
        <label className="flex h-11 items-center gap-3 rounded-xl border bg-surface px-4 focus-within:border-brand">
          <Search className="size-4.5 shrink-0" />
          <input
            type="search"
            aria-label={t("admin.fields.search")}
            placeholder={t("admin.fields.search")}
            maxLength={100}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            className="min-w-0 flex-1 bg-transparent text-base outline-none placeholder:text-text-secondary"
          />
        </label>
        <Tabs
          labels={[
            t("admin.fields.all"),
            t("admin.fields.status.Active"),
            t("admin.fields.status.Hidden"),
          ]}
          active={tab}
          onChange={setTab}
        />
      </div>

      {data.items.length === 0 ? (
        <p className="p-12 text-center text-text-secondary">
          {t("admin.fields.empty")}
        </p>
      ) : (
        <Table
          columns={[...columns.map((c) => t(`admin.fields.${c}`)), ""]}
        >
          {data.items.map((complex) => (
            <ComplexRow key={complex.id} complex={complex} />
          ))}
        </Table>
      )}
    </div>
  );
}
