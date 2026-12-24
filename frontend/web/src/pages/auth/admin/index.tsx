import { useTranslation } from "react-i18next";
import { Navigate } from "react-router";
import { useAuth } from "@/shared/auth/authSlice";
import { NoAccess } from "@/shared/auth/NoAccess";
import { PhoneForm } from "@/shared/auth/PhoneForm";
import { LanguageSwitcher } from "@/shared/ui/language-switcher";
import { Logo } from "@/shared/ui/logo";

export default function AdminLoginPage() {
  const { t } = useTranslation();
  const { user } = useAuth();

  if (user?.roles.includes("Admin")) return <Navigate to="/admin" replace />;

  return (
    <main className="flex min-h-dvh items-center justify-center bg-ink px-4 py-6 sm:px-6 sm:py-12">
      <div className="flex w-full max-w-110 flex-col gap-5.5 rounded-3xl bg-surface p-5 sm:p-9">
        <Logo large />
        <div className="flex flex-col gap-1.5">
          <h1 className="font-heading text-[28px] leading-9 font-semibold">{t("admin.loginTitle")}</h1>
          <p className="text-[15px] leading-5 text-text-secondary">
            {t("admin.loginText")} {t("auth.subtitle")}
          </p>
        </div>

        {user ? <NoAccess phone={user.phone} /> : <PhoneForm />}

        <div className="flex justify-end">
          <LanguageSwitcher />
        </div>
      </div>
    </main>
  );
}
