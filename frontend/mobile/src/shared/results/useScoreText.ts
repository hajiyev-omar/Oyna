import { useTranslation } from "react-i18next";
import type { Score } from "@/shared/api/resultsApi";

// "White 5 : 3 Black"
export function useScoreText() {
  const { t } = useTranslation();
  return (score: Score | null) =>
    score ? `${t("split.sideA")} ${score.scoreA} : ${score.scoreB} ${t("split.sideB")}` : "–";
}
