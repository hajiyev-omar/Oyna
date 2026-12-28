import { Eye, EyeOff } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { Complex } from "@/shared/api/types";
import { daysLeft } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { SmallButton } from "@/shared/ui/small-button";
import { ComplexForm } from "./ComplexForm";

export function ComplexRow({ complex }: { complex: Complex }) {
  const { t } = useTranslation();
  const [showForm, setShowForm] = useState(false);

  const isHidden = complex.status === "Hidden";

  return (
    <>
      <tr>
        <td>{complex.name}</td>
        <td>{complex.companyName}</td>
        <td>{complex.fieldCount}</td>
        <td>
          <Badge tone={isHidden ? "danger" : "success"}>
            {t(`admin.fields.status.${complex.status}`)}
            {complex.hiddenUntil &&
              ` · ${t("admin.fields.daysLeft", { count: daysLeft(complex.hiddenUntil) })}`}
          </Badge>
        </td>
        <td className="text-right">
          <SmallButton variant="outline" onClick={() => setShowForm(!showForm)}>
            {isHidden ? (
              <Eye className="size-4.5" />
            ) : (
              <EyeOff className="size-4.5" />
            )}
            {t(isHidden ? "admin.fields.show" : "admin.fields.hide")}
          </SmallButton>
        </td>
      </tr>
      {showForm && (
        <tr>
          <td colSpan={5}>
            <ComplexForm complex={complex} onDone={() => setShowForm(false)} />
          </td>
        </tr>
      )}
    </>
  );
}
