import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { UserCard } from "@/shared/api/types";
import { useUserActionMutation } from "@/shared/api/usersApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatDateTime } from "@/shared/lib/format";
import { InfoItem } from "@/shared/ui/info-item";
import { SmallButton } from "@/shared/ui/small-button";
import { Textarea } from "@/shared/ui/textarea";

export function UnblockForm({ user }: { user: UserCard }) {
  const { t } = useTranslation();
  const [reason, setReason] = useState("");
  const [runAction, { isLoading, error }] = useUserActionMutation();

  const { id, block } = user;
  if (!block) return null;

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    runAction({ id, action: "unblock", reason: reason.trim() });
  }

  return (
    <form
      onSubmit={handleSubmit}
      className="flex flex-col gap-3 rounded-2xl border border-danger bg-surface px-4 py-5 sm:px-6"
    >
      <h2 className="text-lg leading-6 font-semibold">
        {t("admin.users.status.Blocked")}
      </h2>

      <InfoItem label={t("admin.users.blockedUntil")}>
        {block.until ? formatDateTime(block.until) : t("admin.users.forever")}
      </InfoItem>
      <InfoItem label={t("admin.fields.reason")}>
        {block.noShows
          ? t("admin.users.autoBlock", { count: block.noShows })
          : (block.reason ?? "—")}
      </InfoItem>

      <Textarea
        label={t("admin.users.unblockReason")}
        maxLength={500}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      />

      <ErrorText error={error} />

      <div>
        <SmallButton
          type="submit"
          variant="success"
          disabled={isLoading || reason.trim().length < 3}
        >
          {t("admin.users.unblock")}
        </SmallButton>
      </div>
    </form>
  );
}
