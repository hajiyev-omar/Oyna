import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  useLiftWritingBanMutation,
  useShowForumMessageMutation,
} from "@/shared/api/forumApi";
import type { ForumReport } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Field } from "@/shared/ui/field";
import { SmallButton } from "@/shared/ui/small-button";

// Shows a hidden message again and ends a writing ban early.
export function UndoForm({ report }: { report: ForumReport }) {
  const { t } = useTranslation();
  const [reason, setReason] = useState("");
  const [show, showing] = useShowForumMessageMutation();
  const [liftBan, lifting] = useLiftWritingBanMutation();

  const { message, authorPast } = report;
  const { author } = message;
  const text = reason.trim();
  const isDisabled =
    showing.isLoading || lifting.isLoading || text.length < 3;

  return (
    <div className="flex flex-col gap-3 border-t pt-4">
      <Field
        label={t("admin.forum.undoReason")}
        maxLength={500}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      />
      <ErrorText error={showing.error ?? lifting.error} />
      <div className="flex flex-wrap gap-2">
        {message.isHidden && (
          <SmallButton
            variant="outline"
            disabled={isDisabled}
            onClick={() => show({ id: message.id, reason: text })}
          >
            {t("admin.forum.showAgain")}
          </SmallButton>
        )}
        {author && authorPast.writingBannedUntil && (
          <SmallButton
            variant="outline"
            disabled={isDisabled}
            onClick={() => liftBan({ id: author.id, reason: text })}
          >
            {t("admin.forum.liftBan")}
          </SmallButton>
        )}
      </div>
    </div>
  );
}
