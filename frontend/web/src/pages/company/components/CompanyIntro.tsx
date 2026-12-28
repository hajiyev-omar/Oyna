import { Mail, Trophy, Users } from "lucide-react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";

const benefits = [
  { name: "teams", icon: Users },
  { name: "email", icon: Mail },
  { name: "leagues", icon: Trophy },
] as const;

// What Oyna gives to a company, next to a form.
export function CompanyIntro({ children }: { children: ReactNode }) {
  const { t } = useTranslation();

  return (
    <div className="grid items-start gap-8 lg:grid-cols-[minmax(0,1fr)_minmax(0,510px)] lg:gap-12">
      <div className="flex flex-col gap-3">
        <h1 className="font-heading text-3xl font-semibold lg:text-[40px] lg:leading-12">
          {t("company.title")}
        </h1>
        <p className="text-text-secondary">{t("company.text")}</p>
        <ul className="mt-1 flex flex-col gap-3">
          {benefits.map(({ name, icon: Icon }) => (
            <li key={name} className="flex items-center gap-3 text-[15px]">
              <span className="flex size-9 shrink-0 items-center justify-center rounded-[10px] bg-brand-soft text-brand-pressed">
                <Icon className="size-4.5" />
              </span>
              {t(`company.benefits.${name}`)}
            </li>
          ))}
        </ul>
      </div>
      {children}
    </div>
  );
}
