import { useTranslation } from "react-i18next";
import { useRestoreSessionMutation } from "@/shared/api/authApi";
import { useAuth } from "@/shared/auth/authSlice";
import { PhoneForm } from "@/shared/auth/PhoneForm";
import { SignOutButton } from "@/shared/auth/SignOutButton";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { Panel } from "@/shared/ui/panel";
import { SimpleHeader } from "@/shared/ui/simple-header";
import { CompanyApplication } from "./components/CompanyApplication";
import { CompanyIntro } from "./components/CompanyIntro";

export default function CompanyPage() {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const [restoreSession] = useRestoreSessionMutation();

  function getContent() {
    if (user) return <CompanyApplication />;
    if (status === "loading") return <Loading />;
    if (status === "error")
      return (
        <LoadError
          text={t("errors.Client.Network")}
          onRetry={() => restoreSession()}
        />
      );
    return (
      <CompanyIntro>
        <Panel title={t("company.signIn")}>
          <p className="mb-3 text-sm text-text-secondary">
            {t("company.signInText")} {t("auth.subtitle")}
          </p>
          <PhoneForm />
        </Panel>
      </CompanyIntro>
    );
  }

  return (
    <div className="min-h-dvh">
      <SimpleHeader>{user && <SignOutButton />}</SimpleHeader>
      <main className="mx-auto max-w-256 px-4 py-8">{getContent()}</main>
    </div>
  );
}
