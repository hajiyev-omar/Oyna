import { useTranslation } from "react-i18next";
import { Select } from "@/shared/ui/select";
import type { FormProps } from "../form";

// "00:00", "00:30" … "24:00"
const times = Array.from({ length: 49 }, (_, index) => {
  const hours = String(Math.floor(index / 2)).padStart(2, "0");
  return `${hours}:${index % 2 ? "30" : "00"}`;
});
const openingTimes = times.slice(0, -1);

// Closing up to 06:00 is the next day.
function getClosingTimes(opensAt: string) {
  const nextDay = times.filter(
    (time) => time > "00:00" && time <= "06:00" && time <= opensAt,
  );
  return [...times.filter((time) => time > opensAt), ...nextDay];
}

export function HoursFields({ form, change }: FormProps) {
  const { t } = useTranslation();
  const opensAt = form.opensAt ?? "";
  const closesAt = form.closesAt ?? "";

  function changeOpening(time: string) {
    const fits = getClosingTimes(time).includes(closesAt);
    change({ opensAt: time, closesAt: fits ? closesAt : "24:00" });
  }

  return (
    <div className="grid grid-cols-2 gap-4">
      <Select
        label={t("owner.application.fields.opensAt")}
        value={opensAt}
        onChange={(e) => changeOpening(e.target.value)}
      >
        {openingTimes.map((time) => (
          <option key={time}>{time}</option>
        ))}
      </Select>
      <Select
        label={t("owner.application.fields.closesAt")}
        value={closesAt}
        onChange={(e) => change({ closesAt: e.target.value })}
      >
        {getClosingTimes(opensAt).map((time) => (
          <option key={time} value={time}>
            {time <= opensAt
              ? `${time} (${t("owner.application.nextDay")})`
              : time}
          </option>
        ))}
      </Select>
    </div>
  );
}
