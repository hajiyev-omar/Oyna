import { useTranslation } from "react-i18next";

export function Loading() {
  const { t } = useTranslation();
  return <p className="p-12 text-center text-text-secondary">{t("common.loading")}</p>;
}
