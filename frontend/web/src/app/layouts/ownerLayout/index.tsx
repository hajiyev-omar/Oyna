import { FilePlus2, Users } from "lucide-react";
import { useTranslation } from "react-i18next";
import { PanelLayout } from "@/app/layouts/panelLayout";
import { useGetMyComplexesQuery } from "@/shared/api/staffApi";

const nav = [
  { path: "/owner/staff", label: "owner.nav.staff", icon: Users },
  {
    path: "/owner/application",
    label: "owner.nav.application",
    icon: FilePlus2,
  },
] as const;

export default function OwnerLayout() {
  const { t } = useTranslation();
  const { data: complexes = [] } = useGetMyComplexesQuery();

  return (
    <PanelLayout
      role={t("owner.role")}
      title={complexes.map((complex) => complex.name).join(", ")}
      person={t("owner.person")}
      nav={nav}
    />
  );
}
