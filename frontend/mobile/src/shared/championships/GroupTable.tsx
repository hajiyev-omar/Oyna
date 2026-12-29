import { useTranslation } from "react-i18next";
import { Pressable, Text, View } from "react-native";
import type { GroupRow } from "@/shared/api/championshipsApi";
import { openTeam } from "@/shared/teams/openTeam";

interface Props {
  // Without it: the only table of a league
  title?: string;
  rows: GroupRow[];
  // So many go on to the play-off.
  winners: number;
}

export function GroupTable({ title, rows, winners }: Props) {
  const { t } = useTranslation();
  const heads = [
    t("championships.played"),
    t("teams.letters.Win"),
    t("teams.letters.Draw"),
    t("teams.letters.Loss"),
  ];

  return (
    <View className="gap-3">
      {title && (
        <Text accessibilityRole="header" className="font-body-bold text-lg leading-6 text-ink">
          {title}
        </Text>
      )}
      <View className="rounded-2xl border border-border bg-surface px-3 py-1">
        <View className="flex-row items-center border-b border-surface-muted py-2">
          <Text className="flex-1 pl-7 font-body text-xs text-text-secondary">
            {t("teams.team")}
          </Text>
          {heads.map((head) => (
            <Text key={head} className="w-6 text-center font-body text-xs text-text-secondary">
              {head}
            </Text>
          ))}
          <Text className="w-11 text-center font-body text-xs text-text-secondary">
            {t("championships.balls")}
          </Text>
          <Text className="w-7 text-right font-body text-xs text-text-secondary">
            {t("championships.points")}
          </Text>
        </View>
        {rows.map((row, index) => (
          <Pressable
            key={row.team.id}
            accessibilityRole="button"
            onPress={() => openTeam(row.team)}
            className={`min-h-11 flex-row items-center py-2 active:opacity-80 ${index < rows.length - 1 ? "border-b border-surface-muted" : ""}`}
          >
            <Text
              className={`w-7 font-heading text-base ${row.place <= winners ? "text-brand" : "text-text-secondary"}`}
            >
              {row.place}
            </Text>
            <Text numberOfLines={2} className="flex-1 font-body-bold text-sm text-ink">
              {row.team.name}
            </Text>
            {[row.played, row.wins, row.draws, row.losses].map((value, column) => (
              <Text key={column} className="w-6 text-center font-body text-sm text-text-secondary">
                {value}
              </Text>
            ))}
            <Text className="w-11 text-center font-body text-sm text-text-secondary">
              {row.goalsFor}:{row.goalsAgainst}
            </Text>
            <Text className="w-7 text-right font-body-bold text-base text-ink">{row.points}</Text>
          </Pressable>
        ))}
      </View>
    </View>
  );
}
