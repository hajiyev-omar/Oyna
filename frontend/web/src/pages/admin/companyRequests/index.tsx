import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetCompanyRequestsQuery } from "@/shared/api/companyRequestsApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { CompanyDetails } from "./components/CompanyDetails";
import { CompanyItem } from "./components/CompanyItem";

export default function CompanyRequestsPage() {
  const { t } = useTranslation();
  const { data, currentData, isError, refetch } = useGetCompanyRequestsQuery();
  const [selectedId, setSelectedId] = useState<string>();

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  // The first one in the list has waited the longest.
  const openId = selectedId ?? data.items[0]?.id;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.companyRequests")}
        subtitle={t("admin.companyRequests.subtitle")}
      />

      {openId ? (
        <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)]">
          <div className="flex flex-col gap-1 rounded-2xl border bg-surface p-2.5">
            {data.items.map((request) => (
              <CompanyItem
                key={request.id}
                request={request}
                isOpen={request.id === openId}
                onOpen={() => setSelectedId(request.id)}
              />
            ))}
          </div>
          <CompanyDetails key={openId} id={openId} />
        </div>
      ) : (
        <p className="p-12 text-center text-text-secondary">
          {t("admin.companyRequests.empty")}
        </p>
      )}
    </div>
  );
}
