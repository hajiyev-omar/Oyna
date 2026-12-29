import { useTranslation } from "react-i18next";
import type { Author } from "@/shared/api/forumApi";
import { bakuDay, bakuTime, formatDay, formatRating } from "@/shared/lib/format";
import { useNow } from "@/shared/lib/useNow";

export function useForumText() {
  const { t } = useTranslation();
  const now = useNow(60_000);

  function duration(time: string) {
    const minutes = Math.max(1, Math.floor((now - Date.parse(time)) / 60_000));
    if (minutes < 60) return t("lobby.minutes", { value: minutes });
    return t("lobby.hours", { value: Math.floor(minutes / 60) });
  }

  return {
    // "2 h", "yesterday", "3 d", "28.12". With `isFull`: "2 h ago"
    time(time: string, isFull = false) {
      const ago = (value: string) => (isFull ? t("forum.ago", { value }) : value);
      const day = bakuDay(time);
      const days = Math.round((Date.parse(bakuDay(now)) - Date.parse(day)) / 86_400_000);
      if (days <= 0) return ago(duration(time));
      if (days === 1) return t("forum.yesterday");
      return days < 7 ? ago(t("lobby.days", { value: days })) : formatDay(day);
    },

    author: (item: { author: Author | null; isOfficial: boolean }) =>
      item.isOfficial ? "Oyna" : (item.author?.name ?? t("forum.deletedUser")),

    // "1 410", "moderator"
    authorDetails({ author, isOfficial }: { author: Author | null; isOfficial: boolean }) {
      if (isOfficial) return t("forum.moderator");
      return author && (author.rating === null ? t("home.newPlayer") : formatRating(author.rating));
    },

    // "12.01, 18:30"
    bannedUntil: (time: string) =>
      t("forum.bannedUntil", { time: `${formatDay(bakuDay(time))}, ${bakuTime(time)}` }),
  };
}
