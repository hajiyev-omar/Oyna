import { useTranslation } from "react-i18next";
import type { ChampionshipItem } from "@/shared/api/types";
import { formatDate, formatMoney } from "@/shared/lib/format";
import { SmallButton } from "@/shared/ui/small-button";
import { getName } from "../getName";
import { ChampionshipStatus } from "./ChampionshipStatus";

export function ChampionshipRow({ item }: { item: ChampionshipItem }) {
  const { t, i18n } = useTranslation();
  const { name, format, system, startsOn, endsOn } = item;

  const isDraft = item.status === "Draft";
  const rules = [
    format,
    system && t(`admin.championships.systems.${system}`),
    item.corporateOnly && t("admin.championships.corporate"),
  ].filter(Boolean);

  return (
    <tr>
      <td className="font-semibold">
        {getName(name, i18n.language) ?? t("admin.championships.noName")}
      </td>
      <td>{rules.join(" · ") || "—"}</td>
      <td>
        {startsOn && endsOn
          ? `${formatDate(startsOn)} – ${formatDate(endsOn)}`
          : "—"}
      </td>
      <td>
        {item.teams} / {item.places ?? "—"}
      </td>
      <td>
        {item.entryFeeMinor === null ? "—" : formatMoney(item.entryFeeMinor)}
      </td>
      <td>
        <ChampionshipStatus status={item.status} />
      </td>
      <td className="text-right">
        <SmallButton
          variant="outline"
          to={
            isDraft
              ? `/admin/championships/${item.id}/edit`
              : `/admin/championships/${item.id}`
          }
        >
          {t(isDraft ? "admin.championships.edit" : "admin.championships.open")}
        </SmallButton>
      </td>
    </tr>
  );
}
