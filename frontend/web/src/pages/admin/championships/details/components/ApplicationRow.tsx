import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { Application, ApplicationStatus } from "@/shared/api/types";
import { formatRating } from "@/shared/lib/format";
import { Badge } from "@/shared/ui/badge";
import { SmallButton } from "@/shared/ui/small-button";
import { ApplicationDetails } from "./ApplicationDetails";

const tones = {
  Waiting: "warning",
  Approved: "success",
  Rejected: "danger",
  Withdrawn: "neutral",
} as const satisfies Record<ApplicationStatus, string>;

interface Props {
  championshipId: string;
  application: Application;
  canDecide: boolean;
}

export function ApplicationRow({
  championshipId,
  application,
  canDecide,
}: Props) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const { status, squadProblems } = application;

  return (
    <>
      <tr>
        <td className="font-semibold">{application.team.name}</td>
        <td>{application.captain.name}</td>
        <td>{formatRating(application, t("admin.users.newPlayer"))}</td>
        <td>
          <span className="flex gap-2">
            <Badge tone={tones[status]}>
              {t(`admin.championships.applications.statuses.${status}`)}
            </Badge>
            {squadProblems.length > 0 && (
              <Badge tone="danger">
                {t("admin.championships.applications.problems", {
                  count: squadProblems.length,
                })}
              </Badge>
            )}
          </span>
        </td>
        <td className="text-right">
          <SmallButton variant="outline" onClick={() => setIsOpen(!isOpen)}>
            {t(isOpen ? "common.close" : "admin.championships.applications.view")}
          </SmallButton>
        </td>
      </tr>
      {isOpen && (
        <tr>
          <td colSpan={5} className="whitespace-normal">
            <ApplicationDetails
              championshipId={championshipId}
              applicationId={application.id}
              canDecide={canDecide}
            />
          </td>
        </tr>
      )}
    </>
  );
}
