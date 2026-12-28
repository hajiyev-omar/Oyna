import { useTranslation } from "react-i18next";
import type { CompanyRequestItem } from "@/shared/api/types";
import { formatDateTime } from "@/shared/lib/format";
import { cn } from "@/shared/lib/utils";

interface Props {
  request: CompanyRequestItem;
  isOpen: boolean;
  onOpen: () => void;
}

export function CompanyItem({ request, isOpen, onOpen }: Props) {
  const { t } = useTranslation();
  const isPending = request.status === "Submitted";

  return (
    <button
      type="button"
      aria-pressed={isOpen}
      onClick={onOpen}
      className={cn(
        "flex flex-col gap-0.5 rounded-xl px-3 py-2.5 text-left",
        isOpen && "bg-brand-soft",
      )}
    >
      <span className="text-[15px] font-semibold">
        {request.companyName || `C-${request.number}`}
      </span>
      <span className="text-[13px] text-text-secondary">
        {isPending
          ? request.emailDomain
          : t(`admin.fieldRequests.status.${request.status}`)}{" "}
        · {formatDateTime(isPending ? request.submittedAt : (request.decidedAt ?? request.submittedAt))}
      </span>
    </button>
  );
}
