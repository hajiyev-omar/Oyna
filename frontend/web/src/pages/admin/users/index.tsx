import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useGetUsersQuery } from "@/shared/api/usersApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatNumber } from "@/shared/lib/format";
import { cn } from "@/shared/lib/utils";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { Pagination } from "@/shared/ui/pagination";
import { SearchInput } from "@/shared/ui/search-input";
import { Table } from "@/shared/ui/table";
import { Tabs } from "@/shared/ui/tabs";
import { UserRow } from "./components/UserRow";

const columns = ["user", "phone", "role", "rating", "statusTitle"] as const;
const roles = [undefined, "Player", "Owner", "Staff", "CompanyHr"] as const;

export default function UsersPage() {
  const { t } = useTranslation();
  const [search, setSearch] = useState("");
  const [tab, setTab] = useState(0);
  const [page, setPage] = useState(1);

  // The server searches from two characters and does not know "(050) 000-00-00".
  const hasLetters = /\p{L}/u.test(search);
  const text = hasLetters ? search.trim() : search.replace(/[\s()-]/g, "");
  const { data, currentData, error, refetch } = useGetUsersQuery({
    search: text.length > 1 ? text : undefined,
    role: roles[tab],
    page,
  });

  // 400 means that the search text does not fit, so the user can correct it.
  const isBadSearch = error && "status" in error && error.status === 400;

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.users")}
        subtitle={t("admin.users.subtitle", {
          total: data ? formatNumber(data.total) : "—",
        })}
      />

      <div className="grid gap-4 xl:grid-cols-[1fr_460px]">
        <SearchInput
          placeholder={t("admin.users.search")}
          value={search}
          onChange={(value) => {
            setSearch(value);
            setPage(1);
          }}
        />
        <Tabs
          labels={roles.map((role) =>
            role ? t(`admin.users.roles.${role}`) : t("admin.users.all"),
          )}
          active={tab}
          onChange={(index) => {
            setTab(index);
            setPage(1);
          }}
        />
      </div>

      {isBadSearch ? (
        <ErrorText error={error} />
      ) : error && !currentData ? (
        <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
      ) : !data ? (
        <Loading />
      ) : data.items.length === 0 ? (
        <p className="p-12 text-center text-text-secondary">
          {t(
            text && !hasLetters
              ? "admin.users.phoneNotFound"
              : "admin.fields.empty",
          )}
        </p>
      ) : (
        // The old list is pale until the answer to the new search comes.
        <div className={cn("flex flex-col gap-6", !currentData && "opacity-40")}>
          {text.length === 1 && (
            <p className="text-sm text-text-secondary">
              {t("errors.Validation.Search")}
            </p>
          )}
          <Table columns={columns.map((c) => t(`admin.users.${c}`))}>
            {data.items.map((user) => (
              <UserRow key={user.id} user={user} />
            ))}
          </Table>
          <Pagination
            page={page}
            pageCount={Math.ceil(data.total / data.pageSize)}
            onChange={setPage}
          />
        </div>
      )}
    </div>
  );
}
