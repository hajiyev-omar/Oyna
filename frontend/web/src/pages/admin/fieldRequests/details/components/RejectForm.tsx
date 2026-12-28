import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Select } from "@/shared/ui/select";
import { SmallButton } from "@/shared/ui/small-button";
import { Textarea } from "@/shared/ui/textarea";

type Reason =
  | "Photos"
  | "Documents"
  | "Address"
  | "Company"
  | "Domain"
  | "Contact"
  | "Other";

interface Props {
  reasons: readonly Reason[];
  messageLabel: string;
  disabled: boolean;
  onReject: (reason: string, message: string) => void;
}

export function RejectForm({
  reasons,
  messageLabel,
  disabled,
  onReject,
}: Props) {
  const { t } = useTranslation();
  const [reason, setReason] = useState<string>(reasons[0]);
  const [message, setMessage] = useState("");

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    onReject(reason, message.trim());
  }

  return (
    <form
      onSubmit={handleSubmit}
      className="flex flex-col gap-3 rounded-2xl border border-danger bg-surface px-4 py-5 sm:px-6"
    >
      <h2 className="text-lg leading-6 font-semibold">
        {t("admin.fieldRequests.rejectTitle")}
      </h2>

      <Select
        label={t("admin.fieldRequests.reason")}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      >
        {reasons.map((value) => (
          <option key={value} value={value}>
            {t(`admin.fieldRequests.reasons.${value}`)}
          </option>
        ))}
      </Select>

      <Textarea
        label={messageLabel}
        value={message}
        onChange={(e) => setMessage(e.target.value)}
      />

      <div>
        <SmallButton
          type="submit"
          variant="danger"
          disabled={disabled || message.trim().length < 3}
        >
          {t("admin.fieldRequests.rejectAndSend")}
        </SmallButton>
      </div>
    </form>
  );
}
