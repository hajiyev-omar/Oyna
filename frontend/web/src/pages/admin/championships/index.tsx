import { Plus } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useGetChampionshipsQuery } from "@/shared/api/championshipsApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { SmallButton } from "@/shared/ui/small-button";
import { Table } from "@/shared/ui/table";
import { ChampionshipRow } from "./components/ChampionshipRow";

const columns = ["name", "format", "dates", "teams", "entryFee", "status"] as const;

export default function ChampionshipsPage() {
  const { t } = useTranslation();
  const { data, currentData, isError, refetch } = useGetChampionshipsQuery();

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.championships")}
        subtitle={t("admin.championships.subtitle", { count: data.total })}
      >
        <SmallButton to="/admin/championships/new">
          <Plus className="size-4.5" />
          {t("admin.championships.new")}
        </SmallButton>
      </PageHeader>

      {data.items.length === 0 ? (
        <p className="p-12 text-center text-text-secondary">
          {t("admin.championships.empty")}
        </p>
      ) : (
        <Table
          columns={[
            ...columns.map((c) => t(`admin.championships.columns.${c}`)),
            "",
          ]}
        >
          {data.items.map((item) => (
            <ChampionshipRow key={item.id} item={item} />
          ))}
        </Table>
      )}
    </div>
  );
}
