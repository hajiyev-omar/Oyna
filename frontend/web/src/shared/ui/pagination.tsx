import { useTranslation } from "react-i18next";
import { SmallButton } from "./small-button";

interface Props {
  page: number;
  pageCount: number;
  onChange: (page: number) => void;
}

export function Pagination({ page, pageCount, onChange }: Props) {
  const { t } = useTranslation();
  if (pageCount <= 1) return null;

  return (
    <div className="flex items-center justify-center gap-4 text-sm">
      <SmallButton
        variant="outline"
        disabled={page === 1}
        onClick={() => onChange(page - 1)}
      >
        {t("common.back")}
      </SmallButton>
      <span>
        {page} / {pageCount}
      </span>
      <SmallButton
        variant="outline"
        disabled={page === pageCount}
        onClick={() => onChange(page + 1)}
      >
        {t("common.next")}
      </SmallButton>
    </div>
  );
}
