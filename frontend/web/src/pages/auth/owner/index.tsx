import { useState, type FormEvent } from "react";
import { ChevronRight } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/shared/ui/button";
import { Input } from "@/shared/ui/input";
import { Label } from "@/shared/ui/label";
import { LanguageSwitcher } from "@/shared/ui/language-switcher";
import { Logo } from "@/shared/ui/logo";

const inputClass = "h-11 rounded-xl bg-card";

export default function OwnerLoginPage() {
  const { t } = useTranslation();
  const [isCodeStep, setIsCodeStep] = useState(false);

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setIsCodeStep(true);
  }

  return (
    <div className="grid min-h-screen lg:grid-cols-2">
      <aside className="hidden flex-col justify-between bg-primary p-12 text-white lg:flex">
        <Logo />
        <div className="space-y-5">
          <h2 className="text-5xl font-semibold">{t("owner.heroTitle")}</h2>
          <p className="text-lg text-white/80">{t("owner.heroText")}</p>
        </div>
        <p className="text-sm text-white/80">© Oyna · Bakı</p>
      </aside>

      <main className="flex items-center justify-center p-6">
        <div className="w-full max-w-md space-y-6">
          <div className="flex justify-end">
            <LanguageSwitcher />
          </div>

          <div className="space-y-2">
            <h1 className="text-3xl font-semibold">{t("owner.title")}</h1>
            <p className="text-muted-foreground">{t("owner.subtitle")}</p>
          </div>

          <form onSubmit={handleSubmit} className="space-y-6">
            <div className="space-y-2">
              <Label htmlFor="phone">{t("owner.phone")}</Label>
              <div className="flex items-center gap-2">
                <span className="font-semibold">+994</span>
                <Input
                  id="phone"
                  type="tel"
                  placeholder="501234567"
                  pattern="[0-9]{9}"
                  maxLength={9}
                  required
                  className={inputClass}
                />
              </div>
            </div>

            {isCodeStep && (
              <div className="space-y-2">
                <Label htmlFor="code">{t("owner.code")}</Label>
                <Input
                  id="code"
                  inputMode="numeric"
                  pattern="[0-9]{6}"
                  maxLength={6}
                  required
                  autoFocus
                  className={inputClass}
                />
              </div>
            )}

            <Button type="submit" className="h-13 w-full rounded-2xl text-base">
              {isCodeStep ? t("owner.submit") : t("owner.getCode")}
            </Button>
          </form>

          <div className="flex flex-wrap justify-between gap-3 border-t pt-6 text-sm">
            <span className="text-muted-foreground">
              {t("owner.notPartner")}
            </span>
            <Link to="/owner/apply" className="flex items-center font-semibold">
              {t("owner.becomePartner")}
              <ChevronRight className="size-4" />
            </Link>
          </div>
        </div>
      </main>
    </div>
  );
}
