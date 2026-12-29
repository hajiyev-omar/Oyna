import { useTranslation } from "react-i18next";

// 90000 seconds → "1 day 1 hour"
export function useDuration() {
  const { t } = useTranslation();

  return (seconds: number) => {
    // The last minute is shown as one minute, not as zero.
    const minutes = Math.ceil(seconds / 60);
    const days = Math.floor(minutes / 1440);
    const hours = Math.floor((minutes % 1440) / 60);
    const parts = [
      days && t("lobby.days", { value: days }),
      hours && t("lobby.hours", { value: hours }),
      // With days left the minutes do not matter.
      !days && minutes % 60 && t("lobby.minutes", { value: minutes % 60 }),
    ];
    return parts.filter(Boolean).join(" ");
  };
}
