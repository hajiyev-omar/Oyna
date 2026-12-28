import { MessageSquare } from "lucide-react";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  useAskPlayersMutation,
  useDecideDisputeMutation,
} from "@/shared/api/disputesApi";
import type { Dispute, DisputeDecision } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { formatScore } from "@/shared/lib/format";
import { RadioCard } from "@/shared/ui/radio-card";
import { SmallButton } from "@/shared/ui/small-button";
import { Textarea } from "@/shared/ui/textarea";

const options = {
  Score: ["ScoreA", "ScoreB", "NoResult"],
  Person: ["Rejected", "NoResult"],
} as const;

export function DecisionForm({ dispute }: { dispute: Dispute }) {
  const { t } = useTranslation();
  const [decision, setDecision] = useState<DisputeDecision>();
  const [reason, setReason] = useState("");
  const [ask, asking] = useAskPlayersMutation();
  const [decide, deciding] = useDecideDisputeMutation();

  const { id, kind, first, second, question } = dispute;
  const isLoading = asking.isLoading || deciding.isLoading;

  function getHint(option: DisputeDecision) {
    if (option === "ScoreA" && first.score) return formatScore(first.score);
    if (option === "ScoreB" && second.score) return formatScore(second.score);
    if (option === "Rejected") return t("admin.disputes.resultStays");
    if (option === "NoResult") return t("admin.disputes.noRating");
    return "—";
  }

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (decision) decide({ id, decision, reason: reason.trim() });
  }

  return (
    <form
      onSubmit={handleSubmit}
      className="flex flex-col gap-3 rounded-2xl border bg-surface px-4 py-5 sm:px-6"
    >
      <h2 className="text-lg leading-6 font-semibold">
        {t("admin.disputes.decision")}
      </h2>

      {options[kind].map((option) => (
        <RadioCard
          key={option}
          name="decision"
          title={t(`admin.disputes.decisions.${option}`)}
          text={getHint(option)}
          checked={decision === option}
          onChange={() => setDecision(option)}
        />
      ))}

      <Textarea
        label={t("admin.disputes.reason")}
        maxLength={500}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
      />

      <ErrorText error={asking.error ?? deciding.error} />

      <div className="flex flex-wrap gap-2">
        <SmallButton
          variant="outline"
          disabled={isLoading || !!question}
          onClick={() => ask(id)}
        >
          <MessageSquare className="size-4.5" />
          {t(question ? "admin.disputes.asked" : "admin.disputes.ask")}
        </SmallButton>
        <SmallButton
          type="submit"
          disabled={isLoading || !decision || reason.trim().length < 3}
        >
          {t("admin.disputes.decide")}
        </SmallButton>
      </div>
    </form>
  );
}
