import { useTranslation } from "react-i18next";
import { Navigate, Outlet } from "react-router";
import { useRestoreSessionMutation } from "@/shared/api/authApi";
import type { Role } from "@/shared/api/types";
import { useAuth } from "@/shared/auth/authSlice";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";

interface Props {
  // Without a role it is enough to be signed in.
  role?: Role;
  loginPath: string;
}

export function RequireRole({ role, loginPath }: Props) {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const [restoreSession] = useRestoreSessionMutation();

  if (status === "loading") return <Loading />;
  // A signed-in user keeps the page: the next request tries again.
  if (status === "error" && !user) return <LoadError text={t("errors.Client.Network")} onRetry={() => restoreSession()} />;

  if (user && (!role || user.roles.includes(role))) return <Outlet />;
  return <Navigate to={loginPath} replace />;
}
