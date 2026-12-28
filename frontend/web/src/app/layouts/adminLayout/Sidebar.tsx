import { LogOut } from "lucide-react";
import { useTranslation } from "react-i18next";
import { NavLink } from "react-router";
import { useSignOutMutation } from "@/shared/api/authApi";
import { useGetDashboardQuery } from "@/shared/api/dashboardApi";
import { useAuth } from "@/shared/auth/authSlice";
import { maskPhone } from "@/shared/lib/phone";
import { cn } from "@/shared/lib/utils";
import { Logo } from "@/shared/ui/logo";
import { adminNav } from "./nav";

export function Sidebar({ onNavigate }: { onNavigate?: () => void }) {
  const { t } = useTranslation();
  const { user } = useAuth();
  // The dashboard page shows the same answer, so this also updates its numbers.
  const { data } = useGetDashboardQuery(undefined, {
    pollingInterval: 60_000,
    refetchOnFocus: true,
  });
  const [signOut, { isError: signOutFailed }] = useSignOutMutation();

  const badges: Record<string, number | undefined> = {
    "/admin/field-requests": data?.fields?.waitingApplications,
    "/admin/company-requests": data?.companies?.waitingApplications,
    "/admin/disputes": data?.disputes?.open,
    "/admin/forum-reports": data?.forum?.openComplaints,
  };

  return (
    <div className="flex h-full flex-col gap-6 overflow-y-auto bg-ink px-4 py-7 text-on-ink">
      <div className="flex flex-col gap-1.5 px-3">
        <Logo />
        <p className="mt-1.5 text-xs leading-[15px] font-semibold tracking-wider text-on-ink-muted">
          {t("admin.role")}
        </p>
        <p className="text-sm leading-[17px] font-semibold">{t("admin.platform")}</p>
      </div>

      <nav aria-label={t("admin.menu")} className="flex flex-col gap-1">
        {adminNav.map((item) => (
          <NavLink
            key={item.path}
            to={item.path}
            end={item.path === "/admin"}
            onClick={onNavigate}
            className={({ isActive }) =>
              cn(
                "flex h-11 shrink-0 items-center gap-3 rounded-xl px-3 text-sm font-medium text-on-ink-muted",
                isActive && "bg-ink-raised font-semibold text-on-ink [&>svg]:text-lime",
              )
            }
          >
            <item.icon className="size-5" />
            <span className="whitespace-nowrap">{t(item.label)}</span>
            {!!badges[item.path] && (
              <span className="ml-auto flex h-5.5 min-w-5.5 items-center justify-center rounded-full bg-warning px-1.5 text-xs font-bold text-warning-foreground">
                {badges[item.path]}
              </span>
            )}
          </NavLink>
        ))}
      </nav>

      <div className="mt-auto space-y-2">
        {signOutFailed && (
          <p role="alert" className="px-3 text-xs text-warning">
            {t("errors.Client.Network")}
          </p>
        )}
        <div className="flex items-center gap-2.5 rounded-xl bg-ink-raised p-3">
          <div className="flex size-9 shrink-0 items-center justify-center rounded-full bg-ink-avatar text-xs font-semibold">
            {t("admin.moderator").charAt(0)}
          </div>
          <div className="flex min-w-0 flex-1 flex-col">
            <span className="text-sm font-semibold">{t("admin.moderator")}</span>
            <span className="text-xs text-on-ink-muted">{user && maskPhone(user.phone)}</span>
          </div>
          <button
            type="button"
            aria-label={t("common.signOut")}
            className="-m-3 flex size-11 items-center justify-center text-on-ink-muted"
            onClick={() => signOut()}
          >
            <LogOut className="size-4.5" />
          </button>
        </div>
      </div>
    </div>
  );
}
