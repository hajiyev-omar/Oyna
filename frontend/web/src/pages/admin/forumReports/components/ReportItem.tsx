import { useTranslation } from "react-i18next";
import type { ForumReportItem } from "@/shared/api/types";
import { cn } from "@/shared/lib/utils";

interface Props {
  item: ForumReportItem;
  isOpen: boolean;
  onOpen: () => void;
}

export function ReportItem({ item, isOpen, onOpen }: Props) {
  const { t } = useTranslation();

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
        {t(`admin.forum.reasons.${item.reason}`)} ·{" "}
        {t("admin.forum.complaintsCount", { count: item.complaints })}
      </span>
      <span className="text-[13px] wrap-anywhere text-text-secondary">
        «{item.title}»
      </span>
    </button>
  );
}
