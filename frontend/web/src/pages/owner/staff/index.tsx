import { useTranslation } from "react-i18next";
import {
  useGetStaffQuery,
  useRemoveStaffMutation,
} from "@/shared/api/staffApi";
import type { StaffMember } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { Table } from "@/shared/ui/table";
import { StaffForm } from "./components/StaffForm";
import { StaffRow } from "./components/StaffRow";

const columns = [
  "person",
  "role",
  "complex",
  "scans",
  "lastActive",
  "status",
] as const;

export default function StaffPage() {
  const { t } = useTranslation();
  const { data: staff, isError, refetch } = useGetStaffQuery();
  const [remove, removing] = useRemoveStaffMutation();

  if (!staff)
    return isError ? (
      <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />
    ) : (
      <Loading />
    );

  function handleRemove({ id, name, complexName }: StaffMember) {
    const question = t("owner.staff.removeQuestion", {
      name,
      complex: complexName,
    });
    if (window.confirm(question)) remove(id);
  }

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("owner.nav.staff")}
        subtitle={t("owner.staff.subtitle")}
      />
      <StaffForm />
      <ErrorText error={removing.error} />

      {staff.length === 0 ? (
        <p className="p-12 text-center text-text-secondary">
          {t("owner.staff.empty")}
        </p>
      ) : (
        <Table columns={[...columns.map((c) => t(`owner.staff.${c}`)), ""]}>
          {staff.map((member) => (
            <StaffRow
              key={member.id}
              member={member}
              disabled={removing.isLoading}
              onRemove={() => handleRemove(member)}
            />
          ))}
        </Table>
      )}
    </div>
  );
}
