import { skipToken } from "@reduxjs/toolkit/query";
import { useTranslation } from "react-i18next";
import { useParams } from "react-router";
import { useGetChampionshipQuery } from "@/shared/api/championshipsApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { ChampionshipEditor } from "./components/ChampionshipEditor";

// Two addresses: /championships/new has no id, /championships/:id/edit has one.
export default function EditChampionshipPage() {
  const { t } = useTranslation();
  const { id } = useParams();
  const { data, isError, refetch } = useGetChampionshipQuery(id ?? skipToken);

  if (!id) return <ChampionshipEditor key="new" />;
  if (data) return <ChampionshipEditor key={id} championship={data} />;
  if (isError)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  return <Loading />;
}
