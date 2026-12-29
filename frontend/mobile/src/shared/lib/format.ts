// Baku is always 4 hours ahead of UTC.
const toBaku = (time: string | number) =>
  new Date(new Date(time).getTime() + 4 * 3_600_000).toISOString();

// "2026-12-28"
export const bakuDay = (time: string | number) => toBaku(time).slice(0, 10);

// "21:00"
export const bakuTime = (time: string | number) => toBaku(time).slice(11, 16);

// "2026-12-28" → "28.12"
export const formatDay = (day: string) => `${day.slice(8)}.${day.slice(5, 7)}`;

// 582 → "09:42"
export const formatTimer = (seconds: number) =>
  [Math.floor(seconds / 60), seconds % 60].map((part) => String(part).padStart(2, "0")).join(":");

export const addDays = (day: string, count: number) =>
  new Date(Date.parse(day) + count * 86_400_000).toISOString().slice(0, 10);

const dayNames = [
  "Sunday",
  "Monday",
  "Tuesday",
  "Wednesday",
  "Thursday",
  "Friday",
  "Saturday",
] as const;

export const dayName = (day: string) => dayNames[new Date(day).getUTCDay()];

// Prices are in qəpik: 5500, 6000 → "55–60"
export const formatPrice = (from: number, to: number) =>
  from === to ? `${from / 100}` : `${from / 100}–${to / 100}`;

// 1540 → "1 540"
export const formatRating = (rating: number) => String(rating).replace(/(?=\d{3}$)/, "\u00a0");

// 1200, 1500 → "1200–1500". The server uses 0 and 5000 for an end without a limit.
export function formatRange(min: number | null, max: number | null) {
  const hasMin = min !== null && min > 0;
  const hasMax = max !== null && max < 5000;
  if (hasMin) return hasMax ? `${min}–${max}` : `${min}+`;
  return hasMax ? `≤ ${max}` : "";
}

// The price of the field for one player: 8000, 14 → "5.7"
export function pricePerPlayer(priceMinor: number, players: number) {
  const price = Math.round(priceMinor / players / 10) * 10;
  return formatPrice(price, price);
}

// 1240 → "1,2"
export function formatKm(meters: number, language: string) {
  const km = (meters / 1000).toFixed(1);
  return language === "en" ? km : km.replace(".", ",");
}

// 46 → "+46"
export function formatChange(change?: number | null) {
  if (change === null || change === undefined) return "—";
  if (change === 0) return "0";
  return change > 0 ? `+${change}` : `−${-change}`;
}
