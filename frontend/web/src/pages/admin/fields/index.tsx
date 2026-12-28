import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetComplexesQuery } from "@/shared/api/complexesApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { SearchInput } from "@/shared/ui/search-input";
import { Table } from "@/shared/ui/table";
import { Tabs } from "@/shared/ui/tabs";
import { ComplexRow } from "./components/ComplexRow";

const columns = ["complex", "owner", "fields", "statusTitle"] as const;
const statuses = [undefined, "Active", "Hidden"] as const;

export default function FieldsPage() {
  const { t } = useTranslation();
  const [search, setSearch] = useState("");
  const [tab, setTab] = useState(0);
  const { data, currentData, isError, refetch } = useGetComplexesQuery({
    search: search.trim() || undefined,
    status: statuses[tab],
  });

  if (isError && !currentData)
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
        <SearchInput
          placeholder={t("admin.fields.search")}
          value={search}
          onChange={setSearch}
        />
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
