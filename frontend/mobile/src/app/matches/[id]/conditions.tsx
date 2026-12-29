import { useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { View } from "react-native";
import { useChangeConditionsMutation, useGetMatchQuery, type Match } from "@/shared/api/matchesApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { ConditionsForm, fromConditions, toConditions } from "@/shared/matches/ConditionsForm";
import { Button } from "@/shared/ui/Button";
import { LoadState } from "@/shared/ui/LoadState";
import { Note } from "@/shared/ui/Note";
import { Screen } from "@/shared/ui/Screen";
import { goBack, ScreenHeader } from "@/shared/ui/ScreenHeader";

export default function ConditionsScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const { user } = useAuth();
  const { data, error, refetch } = useGetMatchQuery(
    { id, userId: user?.id ?? "" },
    { skip: !user },
  );

  return data ? <Conditions match={data} /> : <LoadState error={error} onRetry={refetch} />;
}

function Conditions({ match }: { match: Match }) {
  const { t } = useTranslation();
  const [conditions, setConditions] = useState(() => fromConditions(match));
  const [changeConditions, { isLoading, error }] = useChangeConditionsMutation();

  async function save() {
    const result = await changeConditions({ id: match.id, ...toConditions(conditions) });
    if (!result.error) goBack();
  }

  return (
    <Screen
      footer={
        <>
          <ErrorText error={error} />
          <Button title={t("lobby.save")} disabled={isLoading} onPress={save} />
        </>
      }
    >
      <ScreenHeader title={t("lobby.changeConditions")} />
      <View className="gap-3.5">
        <ConditionsForm value={conditions} onChange={setConditions} />
        <Note tone="info">{t("lobby.conditionsNote")}</Note>
      </View>
    </Screen>
  );
}
