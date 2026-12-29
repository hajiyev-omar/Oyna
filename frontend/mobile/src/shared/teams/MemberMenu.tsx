import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, View } from "react-native";
import {
  useHandOverTeamMutation,
  useRemoveTeamMemberMutation,
  useSetTeamRoleMutation,
  type TeamMember,
} from "@/shared/api/teamsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { MenuRow } from "@/shared/profile/MenuRow";
import { Button } from "@/shared/ui/Button";
import { Sheet } from "@/shared/ui/Sheet";

interface Props {
  teamId: string;
  member: TeamMember;
  isCaptain: boolean;
  onClose: () => void;
}

// It is mounted only while it is open, so it always starts with the menu.
export function MemberMenu({ teamId, member, isCaptain, onClose }: Props) {
  const { t } = useTranslation();
  // An action that needs a second question
  const [question, setQuestion] = useState<"handOver" | "remove">();
  const [setRole, roleChange] = useSetTeamRoleMutation();
  const [handOver, handingOver] = useHandOverTeamMutation();
  const [removeMember, removal] = useRemoveTeamMemberMutation();
  const isLoading = roleChange.isLoading || handingOver.isLoading || removal.isLoading;
  const player = { teamId, playerId: member.id };
  const isDeputy = member.role === "Deputy";

  async function changeRole() {
    const { error } = await setRole({ ...player, role: isDeputy ? "Player" : "Deputy" });
    if (!error) onClose();
  }

  async function confirm() {
    const { error } = await (question === "remove" ? removeMember(player) : handOver(player));
    if (!error) onClose();
  }

  return (
    <Sheet isOpen onClose={onClose}>
      {question ? (
        <View className="gap-3 pb-1">
          <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
            {t(`teams.${question}Title`, { name: member.name })}
          </Text>
          <Text className="font-body text-sm text-text-secondary">
            {t(`teams.${question}Text`)}
          </Text>
          <ErrorText error={handingOver.error ?? removal.error} />
          <Button
            variant={question === "remove" ? "danger" : "primary"}
            title={t(`teams.${question}`)}
            disabled={isLoading}
            onPress={confirm}
          />
        </View>
      ) : (
        <>
          <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
            {member.name}
          </Text>
          {isCaptain && (
            <>
              <MenuRow
                icon="person"
                title={t(isDeputy ? "teams.makePlayer" : "teams.makeDeputy")}
                disabled={isLoading}
                onPress={changeRole}
              />
              <MenuRow
                icon="split"
                title={t("teams.handOver")}
                disabled={isLoading}
                onPress={() => setQuestion("handOver")}
              />
            </>
          )}
          <MenuRow
            isDanger
            isLast
            icon="exit"
            title={t("teams.remove")}
            disabled={isLoading}
            onPress={() => setQuestion("remove")}
          />
          <ErrorText error={roleChange.error} />
        </>
      )}
    </Sheet>
  );
}
