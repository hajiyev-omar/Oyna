import { useTranslation } from "react-i18next";
import type { Dispute } from "@/shared/api/resultsApi";
import { Note } from "@/shared/ui/Note";

// Whom a dispute about a person is about.
export function DisputeSubject({ dispute, userId }: { dispute: Dispute; userId: string }) {
  const { t } = useTranslation();
  if (!dispute.player) return null;

  return (
    <Note tone="info">
      {dispute.player.id === userId
        ? t("dispute.aboutYou")
        : t("dispute.about", { name: dispute.player.name })}
    </Note>
  );
}
