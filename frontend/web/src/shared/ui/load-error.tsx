import { useTranslation } from "react-i18next";
import { Button } from "@/shared/ui/button";

export function LoadError({ text, onRetry }: { text: string; onRetry: () => void }) {
  const { t } = useTranslation();

  return (
    <div className="flex flex-col items-center gap-4 p-12">
      <p>{text}</p>
      <Button onClick={onRetry}>{t("common.retry")}</Button>
    </div>
  );
}
