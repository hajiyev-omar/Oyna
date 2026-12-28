import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import type { DisputeParty } from "@/shared/api/types";
import { formatScore } from "@/shared/lib/format";
import { DisputeFileView } from "./DisputeFileView";

interface Props {
  title: string;
  disputeId: string;
  party: DisputeParty;
  children?: ReactNode;
}

export function PartyCard({ title, disputeId, party, children }: Props) {
  const { t } = useTranslation();
  const { player, score, text, files } = party;

  return (
    <section className="flex flex-col gap-3 rounded-2xl border bg-surface p-6">
      <h2 className="text-xs font-semibold text-text-secondary uppercase">
        {title}
      </h2>
      {player ? (
        <Link to={`/admin/users/${player.id}`} className="font-semibold">
          {player.name}
        </Link>
      ) : (
        "—"
      )}
      {children}
      {score && (
        <p className="font-heading text-[40px] leading-12 font-semibold">
          {formatScore(score)}
        </p>
      )}
      <p className="text-sm wrap-anywhere text-text-secondary">
        {text ? `«${text}»` : t("admin.disputes.noText")}
      </p>
      {files.map((file) => (
        <DisputeFileView key={file.id} disputeId={disputeId} file={file} />
      ))}
    </section>
  );
}
