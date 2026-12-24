import { ChevronLeft } from "lucide-react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { LanguageSwitcher } from "@/shared/ui/language-switcher";
import { ThemeSwitcher } from "@/shared/ui/theme-switcher";

interface Props {
  title: string;
  subtitle?: string;
  backTo?: string;
  children?: ReactNode;
}

export function PageHeader({ title, subtitle, backTo, children }: Props) {
  const { t } = useTranslation();

  return (
    <header className="flex flex-wrap items-center justify-between gap-x-4 gap-y-3">
      <div>
        {backTo && (
          <Link
            to={backTo}
            className="inline-flex items-center gap-1.5 text-sm font-semibold text-brand-pressed pointer-coarse:h-11"
          >
            <ChevronLeft className="size-4" />
            {t("common.back")}
          </Link>
        )}
        <h1 className="font-heading text-[26px] leading-8 font-semibold lg:text-[32px] lg:leading-10">{title}</h1>
        {subtitle && <p className="text-sm text-text-secondary">{subtitle}</p>}
      </div>
      <div className="flex flex-wrap items-center gap-2.5">
        {children}
        <ThemeSwitcher />
        <LanguageSwitcher />
      </div>
    </header>
  );
}
