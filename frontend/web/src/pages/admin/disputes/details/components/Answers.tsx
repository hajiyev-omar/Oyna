import { useTranslation } from "react-i18next";
import type { Dispute } from "@/shared/api/types";
import { formatScore } from "@/shared/lib/format";
import { InfoRow } from "@/shared/ui/info-row";
import { Panel } from "@/shared/ui/panel";

// What the players answered to the question of the admin.
export function Answers({ dispute }: { dispute: Dispute }) {
  const { t } = useTranslation();
  const { kind, question, first, second } = dispute;
  if (!question) return null;

  const { counts } = question;
  const rows =
    kind === "Score"
      ? [
          [first.score ? formatScore(first.score) : "—", counts.scoreA],
          [second.score ? formatScore(second.score) : "—", counts.scoreB],
        ]
      : [
          [t("admin.disputes.answers.samePerson"), counts.samePerson],
          [t("admin.disputes.answers.otherPerson"), counts.otherPerson],
        ];

  return (
    <Panel title={t("admin.disputes.answers.title")}>
      {rows.map(([label, count], index) => (
        <InfoRow key={index} label={String(label)} value={String(count)} />
      ))}
      <InfoRow
        label={t("admin.disputes.answers.dontKnow")}
        value={String(counts.dontKnow)}
      />
      <InfoRow
        label={t("admin.disputes.answers.notAnswered")}
        value={String(counts.notAnswered)}
      />
    </Panel>
  );
}
