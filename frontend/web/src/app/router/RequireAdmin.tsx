import { useTranslation } from "react-i18next";
import { Navigate, Outlet } from "react-router";
import { useRestoreSessionMutation } from "@/shared/api/authApi";
import { useAuth } from "@/shared/auth/authSlice";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";

export function RequireAdmin() {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const [restoreSession] = useRestoreSessionMutation();

  if (status === "loading") return <Loading />;
  if (status === "error") return <LoadError text={t("errors.Client.Network")} onRetry={() => restoreSession()} />;

  if (user?.roles.includes("Admin")) return <Outlet />;
  return <Navigate to="/admin/login" replace />;
}
