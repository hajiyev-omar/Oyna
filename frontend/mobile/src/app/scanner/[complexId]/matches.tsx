import { router, useLocalSearchParams } from "expo-router";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { ScrollView, Text, View } from "react-native";
import { useGetDayQuery } from "@/shared/api/scannerApi";
import { useAuth } from "@/shared/auth/authSlice";
import { ErrorText } from "@/shared/auth/ErrorText";
import { dayName, formatDay } from "@/shared/lib/format";
import { DayMatchCard } from "@/shared/scanner/DayMatchCard";
import { Chip } from "@/shared/ui/Chip";
import { LoadState } from "@/shared/ui/LoadState";
import { Screen } from "@/shared/ui/Screen";
import { ScreenHeader } from "@/shared/ui/ScreenHeader";
import { Segments } from "@/shared/ui/Segments";

// S-04: matches of the working day, field by field.
export default function DayMatchesScreen() {
  const { t } = useTranslation();
  const { complexId } = useLocalSearchParams<{ complexId: string }>();
  const { user } = useAuth();
  const { data, error, refetch } = useGetDayQuery(
    { complexId, userId: user?.id ?? "" },
    { skip: !user, refetchOnMountOrArgChange: true, pollingInterval: 30_000 },
  );
  const [chosenField, setChosenField] = useState<string>();

  const isRemoved = error && "status" in error && error.status === 403;
  if (!data || isRemoved) return <LoadState error={error} onRetry={refetch} />;

  const now = Date.parse(data.serverTime);
  // The field where people come now, or will come next.
  const next = data.matches.find((match) => Date.parse(match.endsAt) > now);
  const fieldId = chosenField ?? next?.fieldId ?? data.fields[0]?.id;
  const matches = data.matches.filter((match) => match.fieldId === fieldId);

  return (
    <Screen>
      <ScreenHeader
        title={t("scanner.today")}
        subtitle={`${data.complexName} · ${t(`shortDays.${dayName(data.date)}`)}, ${formatDay(data.date)}`}
      />
      <View className="gap-2.5">
        <ErrorText error={error} />
        {data.fields.length > 3 && (
          // Many names do not fit in one row.
          <ScrollView horizontal showsHorizontalScrollIndicator={false}>
            <View className="flex-row gap-2 py-1">
              {data.fields.map(({ id, name }) => (
                <Chip
                  key={id}
                  title={name}
                  selected={id === fieldId}
                  onPress={() => setChosenField(id)}
                />
              ))}
            </View>
          </ScrollView>
        )}
        {data.fields.length > 1 && data.fields.length <= 3 && (
          <Segments
            options={data.fields.map(({ id, name }) => ({ value: id, title: name }))}
            value={fieldId}
            onChange={setChosenField}
          />
        )}
        {matches.length === 0 && (
          <Text className="py-6 text-center font-body text-base text-text-secondary">
            {t("scanner.emptyDay")}
          </Text>
        )}
        {matches.map((match) => (
          <DayMatchCard
            key={match.id}
            match={match}
            serverTime={data.serverTime}
            onLetIn={(playerId) =>
              router.push({
                pathname: "/scanner/[complexId]/manual",
                params: { complexId, matchId: match.id, playerId },
              })
            }
          />
        ))}
      </View>
    </Screen>
  );
}
