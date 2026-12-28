import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { UserAction, UserCard } from "@/shared/api/types";
import { useUserActionMutation } from "@/shared/api/usersApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatDate, minutesBetween } from "@/shared/lib/format";
import { formatLocal, toLocalDigits } from "@/shared/lib/phone";
import { Badge } from "@/shared/ui/badge";
import { Field } from "@/shared/ui/field";
import { InfoRow } from "@/shared/ui/info-row";
import { Panel } from "@/shared/ui/panel";
import { SmallButton } from "@/shared/ui/small-button";

export function LoginPanel({ user }: { user: UserCard }) {
  const { t } = useTranslation();
  const [reason, setReason] = useState("");
  const [digits, setDigits] = useState("");
  const [runAction, { isLoading, isSuccess, error }] = useUserActionMutation();

  const { id, loginLockedUntil, phoneHistory, serverTime } = user;
  const isDisabled = isLoading || reason.trim().length < 3;

  async function run(form: Pick<UserAction, "action" | "phone">) {
    const result = await runAction({ id, reason: reason.trim(), ...form });
    if (result.error) return;
    setReason("");
    setDigits("");
  }

  return (
    <Panel
      title={t("admin.users.loginTitle")}
      badge={
        loginLockedUntil && (
          <Badge tone="danger">
            {t("admin.users.loginLocked", {
              minutes: minutesBetween(serverTime, loginLockedUntil),
            })}
          </Badge>
        )
      }
    >
      <div className="mt-2 grid gap-x-6 gap-y-4 md:grid-cols-2">
        <div>
          {phoneHistory.map((item) => (
            <InfoRow
              key={item.since}
              label={item.phone}
              value={`${formatDate(item.since)} – ${item.until ? formatDate(item.until) : t("admin.users.now")}`}
            />
          ))}
        </div>

        <div className="flex flex-col gap-3">
          <Field
            label={t("admin.fields.reason")}
            maxLength={500}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
          />
          <div>
            <SmallButton
              disabled={isDisabled}
              onClick={() => run({ action: "clear-login-lock" })}
            >
              {t("admin.users.clearLoginLock")}
            </SmallButton>
          </div>

          <Field
            label={t("admin.users.newPhone")}
            prefix="+994"
            type="tel"
            placeholder="00 000 00 00"
            value={formatLocal(digits)}
            onChange={(e) => setDigits(toLocalDigits(e.target.value))}
          />
          <div>
            <SmallButton
              variant="outline"
              disabled={isDisabled || digits.length < 9}
              onClick={() => run({ action: "phone", phone: "+994" + digits })}
            >
              {t("admin.users.changePhone")}
            </SmallButton>
          </div>

          <ErrorText error={error} />
          {isSuccess && (
            <p role="status" className="text-sm text-brand-pressed">
              {t("admin.users.done")}
            </p>
          )}
          <p className="text-xs text-text-secondary">
            {t("admin.users.logHint")}
          </p>
        </div>
      </div>
    </Panel>
  );
}
