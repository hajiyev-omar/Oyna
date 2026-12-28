// The design separates thousands with a space in every language.
const numbers = new Intl.NumberFormat("ru");

export function formatNumber(value: number) {
  return numbers.format(value);
}

export function formatMoney(qepik: number) {
  return `${formatNumber(qepik / 100)} AZN`;
}

export function formatChange(value: number) {
  return value > 0 ? `+${formatNumber(value)}` : formatNumber(value);
}

export function percent(part: number, total: number) {
  return total === 0 ? 0 : Math.round((part / total) * 100);
}

const bakuTime = new Intl.DateTimeFormat("ru", {
  dateStyle: "short",
  timeStyle: "short",
  timeZone: "Asia/Baku",
});

export function formatDateTime(iso: string) {
  return bakuTime.format(new Date(iso));
}

export function daysLeft(iso: string) {
  const day = 24 * 60 * 60 * 1000;
  return Math.max(1, Math.ceil((new Date(iso).getTime() - Date.now()) / day));
}
