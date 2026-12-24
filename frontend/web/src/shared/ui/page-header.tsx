import { LanguageSwitcher } from "@/shared/ui/language-switcher";
import { ThemeSwitcher } from "@/shared/ui/theme-switcher";

export function PageHeader({ title, subtitle }: { title: string; subtitle?: string }) {
  return (
    <header className="flex flex-wrap items-center justify-between gap-x-4 gap-y-3">
      <div>
        <h1 className="font-heading text-[26px] leading-8 font-semibold lg:text-[32px] lg:leading-10">{title}</h1>
        {subtitle && <p className="text-sm text-text-secondary">{subtitle}</p>}
      </div>
      <div className="flex items-center gap-2.5">
        <ThemeSwitcher />
        <LanguageSwitcher />
      </div>
    </header>
  );
}
