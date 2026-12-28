import { useTranslation } from "react-i18next";
import type { ChampionshipItem, ChampionshipStatus } from "@/shared/api/types";
import { formatDate, formatMoney } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { SmallButton } from "@/shared/ui/small-button";
import { getName } from "../getName";

const tones = {
  Draft: "neutral",
  Registration: "warning",
  Closed: "warning",
  Running: "success",
  Finished: "neutral",
  Cancelled: "danger",
} as const satisfies Record<ChampionshipStatus, string>;

export function ChampionshipRow({ item }: { item: ChampionshipItem }) {
  const { t, i18n } = useTranslation();
  const { name, format, system, startsOn, endsOn } = item;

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
        <Badge tone={tones[item.status]}>
          {t(`admin.championships.statuses.${item.status}`)}
        </Badge>
      </td>
      <td className="text-right">
        <SmallButton
          variant="outline"
          to={`/admin/championships/${item.id}/edit`}
        >
          {t(
            item.status === "Draft"
              ? "admin.championships.edit"
              : "admin.championships.open",
          )}
        </SmallButton>
      </td>
    </tr>
  );
}
