import { ChevronRight } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Link, Navigate } from "react-router";
import { useAuth } from "@/shared/auth/authSlice";
import { PhoneForm } from "@/shared/auth/PhoneForm";
import { LanguageSwitcher } from "@/shared/ui/language-switcher";
import { Logo } from "@/shared/ui/logo";

// One sign-in for owners and for those who want to become one.
export default function OwnerLoginPage({
  isNewPartner = false,
}: {
  isNewPartner?: boolean;
}) {
  const { t } = useTranslation();
  const { user } = useAuth();

  if (user) {
    const isOwner = user.roles.includes("Owner") && !isNewPartner;
    return (
      <Navigate to={isOwner ? "/owner/staff" : "/owner/application"} replace />
    );
  }

  return (
    <div className="flex min-h-dvh flex-col lg:flex-row">
      <section className="flex flex-col justify-between gap-10 bg-ink p-6 text-on-ink lg:w-1/2 lg:p-12">
        <Logo />
        <div className="flex flex-col gap-4">
          <Pitch />
          <h2 className="font-heading text-3xl font-semibold lg:text-5xl lg:leading-14">
            {t("owner.login.slogan")}
          </h2>
          <p className="text-on-ink-muted lg:text-lg">
            {t("owner.login.sloganText")}
          </p>
        </div>
        <p className="hidden text-sm text-on-ink-muted lg:block">
          © Oyna · Bakı
        </p>
      </section>

      <main className="flex flex-1 items-center justify-center px-4 py-8 sm:px-6">
        <div className="flex w-full max-w-105 flex-col gap-6">
          <div className="flex justify-end">
            <LanguageSwitcher />
          </div>
          <div className="flex flex-col gap-1.5">
            <h1 className="font-heading text-[32px] leading-10 font-semibold">
              {t(
                isNewPartner ? "owner.login.partnerTitle" : "owner.login.title",
              )}
            </h1>
            <p className="text-text-secondary">
              {isNewPartner && t("owner.login.partnerText")}{" "}
              {t("auth.subtitle")}
            </p>
          </div>

          <PhoneForm />

          <div className="flex flex-wrap items-center justify-between gap-x-4 border-t pt-3 text-sm">
            <span className="text-text-secondary">
              {t(
                isNewPartner
                  ? "owner.login.isPartner"
                  : "owner.login.notPartner",
              )}
            </span>
            <Link
              to={isNewPartner ? "/owner/login" : "/owner/become-partner"}
              className="inline-flex h-11 items-center gap-1.5 font-semibold text-brand-pressed"
            >
              {t(isNewPartner ? "auth.submit" : "owner.login.becomePartner")}
              <ChevronRight className="size-4" />
            </Link>
          </div>
        </div>
      </main>
    </div>
  );
}

function Pitch() {
  return (
    <svg
      viewBox="0 0 360 158"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      aria-hidden="true"
      className="hidden w-90 text-lime/45 lg:block"
    >
      <rect x="3" y="2" width="354" height="153" rx="2" />
      <path d="M180 2v153M3 42h43v72H3M357 42h-43v72h43" />
      <circle cx="180" cy="78" r="26" />
    </svg>
  );
}
