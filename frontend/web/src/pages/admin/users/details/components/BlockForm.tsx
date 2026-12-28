import { Ban, TriangleAlert } from "lucide-react";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { UserAction, UserCard } from "@/shared/api/types";
import { useUserActionMutation } from "@/shared/api/usersApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatDateTime } from "@/shared/lib/format";
import { Note } from "@/shared/ui/note";
import { Select } from "@/shared/ui/select";
import { SmallButton } from "@/shared/ui/small-button";
import { Textarea } from "@/shared/ui/textarea";

const periods = [1, 3, 7, 14, 30];

export function BlockForm({ user }: { user: UserCard }) {
  const { t } = useTranslation();
  const [days, setDays] = useState("7");
  const [reason, setReason] = useState("");
  const [matches, setMatches] = useState<"Remove" | "Keep">("Remove");
  const [runAction, { isLoading, error }] = useUserActionMutation();

  const { id, warning, upcomingMatches } = user;
  const isDisabled = isLoading || reason.trim().length < 3;

  async function run(form: Pick<UserAction, "action" | "days" | "matches">) {
    const result = await runAction({ id, reason: reason.trim(), ...form });
    if (!result.error) setReason("");
  }

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    // An empty value is "for good".
    run({ action: "block", days: days ? Number(days) : null, matches });
  }

  return (
    <form
      onSubmit={handleSubmit}
      className="flex flex-col gap-3 rounded-2xl border border-danger bg-surface px-4 py-5 sm:px-6"
    >
      <h2 className="text-lg leading-6 font-semibold">
        {t("admin.users.blockTitle")}
      </h2>

      {warning && (
        <Note tone="warning">
          {t("admin.users.status.Warned")}: {warning.reason}
        </Note>
      )}

      <Select
        label={t("admin.users.period")}
        value={days}
        onChange={(e) => setDays(e.target.value)}
      >
        {periods.map((count) => (
          <option key={count} value={count}>
            {t("admin.fields.daysLeft", { count })}
          </option>
        ))}
        <option value="">{t("admin.users.forever")}</option>
      </Select>

      <Textarea
        label={t("admin.users.blockReason")}
        maxLength={500}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      />

      {upcomingMatches.length > 0 && (
        <fieldset className="flex flex-col gap-2 text-sm">
          <legend className="mb-1.5 font-semibold">
            {t("admin.users.upcoming")}
          </legend>
          {upcomingMatches.map((match) => (
            <p key={match.id} className="text-text-secondary">
              {formatDateTime(match.startsAt)} · {match.complexName},{" "}
              {match.fieldName}
            </p>
          ))}
          {(["Remove", "Keep"] as const).map((value) => (
            <label
              key={value}
              className="flex cursor-pointer items-center gap-3 rounded-xl border px-4 py-3 has-checked:border-brand"
            >
              <input
                type="radio"
                name="matches"
                checked={matches === value}
                onChange={() => setMatches(value)}
                className="size-5 shrink-0 accent-brand"
              />
              <span>
                <span className="block font-semibold">
                  {t(`admin.users.matchChoice.${value}`)}
                </span>
                <span className="text-xs text-text-secondary">
                  {t(`admin.users.matchChoice.${value}Hint`)}
                </span>
              </span>
            </label>
          ))}
        </fieldset>
      )}

      <ErrorText error={error} />

      <div className="flex flex-wrap gap-2">
        <SmallButton
          variant="outline"
          disabled={isDisabled}
          onClick={() => run({ action: "warn" })}
        >
          <TriangleAlert className="size-4.5" />
          {t("admin.users.warn")}
        </SmallButton>
        <SmallButton type="submit" variant="danger" disabled={isDisabled}>
          <Ban className="size-4.5" />
          {t("admin.users.block")}
        </SmallButton>
        {warning && (
          <SmallButton
            variant="outline"
            disabled={isDisabled}
            onClick={() => run({ action: "clear-warning" })}
          >
            {t("admin.users.clearWarning")}
          </SmallButton>
        )}
      </div>
    </form>
  );
}
