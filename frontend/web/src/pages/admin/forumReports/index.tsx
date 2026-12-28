import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetForumReportsQuery } from "@/shared/api/forumApi";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { Tabs } from "@/shared/ui/tabs";
import { ReportDetails } from "./components/ReportDetails";
import { ReportItem } from "./components/ReportItem";

const tabs = ["Open", "Hidden"] as const;

export default function ForumReportsPage() {
  const { t } = useTranslation();
  const [tab, setTab] = useState(0);
  const [selectedId, setSelectedId] = useState<string>();
  const { data, currentData, isError, refetch } = useGetForumReportsQuery(tabs[tab]);

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  // After a decision the message leaves the list, then the first one is opened.
  const open =
    data.items.find((item) => item.messageId === selectedId) ?? data.items[0];

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.forumReports")}
        subtitle={t("admin.forum.subtitle", { count: data.openComplaints })}
      />

      <Tabs
        labels={[t("admin.forum.open"), t("admin.forum.hidden")]}
        active={tab}
        onChange={setTab}
      />

      {open ? (
        <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)]">
          <div className="flex flex-col gap-1 rounded-2xl border bg-surface p-2.5">
            {data.items.map((item) => (
              <ReportItem
                key={item.messageId}
                item={item}
                isOpen={item === open}
                onOpen={() => setSelectedId(item.messageId)}
              />
            ))}
          </div>
          <ReportDetails key={open.messageId} messageId={open.messageId} />
        </div>
      ) : (
        <p className="p-12 text-center text-text-secondary">
          {t("admin.forum.empty")}
        </p>
      )}
    </div>
  );
}
