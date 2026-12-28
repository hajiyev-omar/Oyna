import { FileText, TriangleAlert } from "lucide-react";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  useGetSettingsQuery,
  useSaveSettingsMutation,
} from "@/shared/api/settingsApi";
import type { SettingName, SettingsValues } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import { PageHeader } from "@/shared/ui/page-header";
import { Panel } from "@/shared/ui/panel";
import { SmallButton } from "@/shared/ui/small-button";
import { SettingField } from "./components/SettingField";
import { SettingsHistory } from "./components/SettingsHistory";

interface Limit {
  name: SettingName;
  min: number;
  max: number;
}

// The limits are the same as on the server.
const matchRules: Limit[] = [
  { name: "freeCancellationHours", min: 0, max: 168 },
  { name: "activeMatchLimit", min: 1, max: 10 },
];
const bookingRules: Limit[] = [
  { name: "holdMinutes", min: 5, max: 30 },
  { name: "minLeadMinutes", min: 45, max: 1440 },
  { name: "entryOpensMinutes", min: 10, max: 120 },
];
const resultRules: Limit[] = [
  { name: "secondCaptainHours", min: 1, max: 72 },
  { name: "noResultHours", min: 24, max: 168 },
  { name: "autoBlockNoShows", min: 1, max: 20 },
];
const allRules = [...matchRules, ...bookingRules, ...resultRules];

// A match needs 45 minutes after the hold: to gather players and to start.
const minutesAfterHold = 45;

export default function SettingsPage() {
  const { t } = useTranslation();
  const { data: settings, currentData, isError, refetch } = useGetSettingsQuery();
  const [save, { isLoading, error, reset }] = useSaveSettingsMutation();

  // Only what the admin has typed and not saved yet
  const [draft, setDraft] = useState<Partial<SettingsValues>>({});
  const [showHistory, setShowHistory] = useState(false);

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!settings) return <Loading />;

  const values = { ...settings, ...draft };
  const changes = allRules.filter(({ name }) => values[name] !== settings[name]);

  function cancel() {
    setDraft({});
    reset();
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    const result = await save(values);
    if (!result.error) setDraft({});
  }

  function renderField({ name, min, max }: Limit) {
    return (
      <SettingField
        key={name}
        name={name}
        min={
          name === "minLeadMinutes" ? values.holdMinutes + minutesAfterHold : min
        }
        max={max}
        value={values[name]}
        isChanged={values[name] !== settings?.[name]}
        onChange={(value) => setDraft({ ...draft, [name]: value })}
      />
    );
  }

  return (
    <div className="flex flex-col gap-6">
      <PageHeader
        title={t("admin.nav.settings")}
        subtitle={t("admin.settings.subtitle")}
      >
        <SmallButton
          variant="outline"
          onClick={() => setShowHistory(!showHistory)}
        >
          <FileText className="size-4.5" />
          {t("admin.settings.history")}
        </SmallButton>
      </PageHeader>

      {showHistory && <SettingsHistory />}

      <form
        onSubmit={handleSubmit}
        className="grid items-start gap-4 xl:grid-cols-[minmax(0,1.7fr)_minmax(0,1fr)]"
      >
        <div className="flex min-w-0 flex-col gap-4">
          <Panel title={t("admin.settings.matchRules")}>
            {matchRules.map(renderField)}
          </Panel>
          <Panel title={t("admin.settings.bookingRules")}>
            {bookingRules.map(renderField)}
          </Panel>
        </div>

        <div className="flex min-w-0 flex-col gap-4">
          <Panel title={t("admin.settings.resultRules")}>
            {resultRules.map(renderField)}
          </Panel>

          {changes.length > 0 && (
            <section className="flex flex-col gap-3 rounded-2xl border border-warning bg-warning-soft px-4 py-5 text-warning-foreground sm:px-6">
              <h2 className="flex items-center gap-3 font-semibold">
                <TriangleAlert className="size-5" />
                {t("admin.settings.confirmTitle")}
              </h2>
              {changes.map(({ name }) => (
                <p key={name} className="text-sm">
                  {t(`admin.settings.names.${name}`)}: {settings[name]} →{" "}
                  {values[name]} {t(`admin.settings.units.${name}`)}
                </p>
              ))}
              <ErrorText error={error} />
              <div className="flex flex-wrap gap-2">
                <SmallButton variant="outline" onClick={cancel}>
                  {t("admin.settings.cancel")}
                </SmallButton>
                <SmallButton type="submit" disabled={isLoading}>
                  {t("admin.settings.confirm")}
                </SmallButton>
              </div>
            </section>
          )}
        </div>
      </form>
    </div>
  );
}
