import { CircleCheck, CircleX, Clock } from "lucide-react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import type { Decision, RequestStatus } from "@/shared/api/types";
import { cn } from "@/shared/lib/utils";

const looks = {
  Submitted: { icon: Clock, color: "bg-warning-soft text-warning-foreground" },
  Approved: { icon: CircleCheck, color: "bg-brand-soft text-brand-pressed" },
  Rejected: { icon: CircleX, color: "bg-danger-bg text-danger-strong" },
};

interface Props {
  status: RequestStatus;
  text: string;
  decision: Decision | null;
  children: ReactNode;
}

// The answer to an application of an owner or a company.
export function StatusCard({ status, text, decision, children }: Props) {
  const { t } = useTranslation();
  const { icon: Icon, color } = looks[status];

  return (
    <>
      <h1 className="font-heading text-[26px] leading-8 font-semibold lg:text-[32px] lg:leading-10">
        {t("owner.status.title")}
      </h1>

      <section className="flex flex-col gap-5 rounded-2xl border bg-surface p-5 sm:p-7">
        <div className="flex items-center gap-4">
          <span
            className={cn(
              "flex size-14 shrink-0 items-center justify-center rounded-full",
              color,
            )}
          >
            <Icon className="size-7" />
          </span>
          <div className="min-w-0">
            <h2 className="text-[22px] leading-7 font-semibold">
              {t(`owner.status.${status}.title`)}
            </h2>
            <p className="text-[15px] text-text-secondary">{text}</p>
          </div>
        </div>

        {status === "Rejected" && decision && (
          <div className="rounded-xl bg-danger-bg px-4 py-3 text-sm">
            {decision.reason && (
              <p className="font-semibold">
                {t(`admin.fieldRequests.reasons.${decision.reason}`)}
              </p>
            )}
            <p className="wrap-anywhere">{decision.message}</p>
          </div>
        )}

        {children}
      </section>
    </>
  );
}
