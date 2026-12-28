import { useTranslation } from "react-i18next";
import { useGetBusyComplexesQuery } from "@/shared/api/championshipsApi";
import type { BusyComplex } from "@/shared/api/types";
import { formatDate } from "@/shared/lib/format";
import { Note } from "@/shared/ui/note";

const maxPeriods = 3;

// Only a warning by the saved values, it stops nothing.
export function BusyWarning({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data } = useGetBusyComplexesQuery(id);

  function getText({ isHidden, hasField, periods }: BusyComplex) {
    if (isHidden) return t("admin.championships.complexHidden");
    if (!hasField) return t("admin.championships.noField");
    if (periods.length === 0) return null;

    const shown = periods
      .slice(0, maxPeriods)
      .map((p) => `${formatDate(p.date)} ${p.from}–${p.to}`)
      .join(", ");
    const more = periods.length - maxPeriods;
    return `${t("admin.championships.busy")} ${shown}${more > 0 ? ` (+${more})` : ""}`;
  }

  return data?.complexes.map((complex) => {
    const text = getText(complex);
    return (
      text && (
        <Note key={complex.id} tone="danger">
          {complex.name}: {text}
        </Note>
      )
    );
  });
}
