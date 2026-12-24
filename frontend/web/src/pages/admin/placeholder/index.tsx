import { useTranslation } from "react-i18next";
import { PageHeader } from "@/shared/ui/page-header";

export default function AdminPlaceholderPage({ title }: { title: string }) {
  const { t } = useTranslation();
  return <PageHeader title={t(title)} />;
}
