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

const bakuHour = new Intl.DateTimeFormat("ru", {
  timeStyle: "short",
  timeZone: "Asia/Baku",
});

export function formatTime(iso: string) {
  return bakuHour.format(new Date(iso));
}

export function formatFileSize(bytes: number) {
  const megabytes = bytes / 1024 / 1024;
  return `${formatNumber(Math.max(0.1, Math.round(megabytes * 10) / 10))} MB`;
}

export function daysLeft(iso: string) {
  const day = 24 * 60 * 60 * 1000;
  return Math.max(1, Math.ceil((new Date(iso).getTime() - Date.now()) / day));
}

const bakuDate = new Intl.DateTimeFormat("ru", {
  dateStyle: "short",
  timeZone: "Asia/Baku",
});

export function formatDate(iso: string) {
  return bakuDate.format(new Date(iso));
}

export function minutesBetween(from: string, to: string) {
  return Math.ceil((new Date(to).getTime() - new Date(from).getTime()) / 60_000);
}

// "—" without a profile, "new" until the player has a rating
export function formatRating(player: { rating: number | null } | null, newText: string) {
  if (!player) return "—";
  return player.rating === null ? newText : formatNumber(player.rating);
}

export function formatScore(score: { scoreA: number; scoreB: number }) {
  return `${score.scoreA} : ${score.scoreB}`;
}

// "2026-12-28", like the dates of the API
export function todayInBaku() {
  return new Date().toLocaleDateString("en-CA", { timeZone: "Asia/Baku" });
}
