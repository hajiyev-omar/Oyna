import { Image, Text, View } from "react-native";
import { useGetTeamLogoQuery } from "@/shared/api/teamsApi";

const tones = {
  light: { box: "bg-surface-muted", text: "text-ink" },
  brand: { box: "bg-brand", text: "text-lime" },
  dark: { box: "bg-night-border", text: "text-surface" },
};

interface Props {
  team: { id: string; name: string; logoUpdatedAt: string | null };
  size: number;
  tone?: keyof typeof tones;
}

// The logo, or two letters of the name while there is none.
export function TeamLogo({ team, size, tone = "light" }: Props) {
  const { data: uri } = useGetTeamLogoQuery(
    { teamId: team.id, logoUpdatedAt: team.logoUpdatedAt ?? "" },
    { skip: !team.logoUpdatedAt },
  );
  const { box, text } = tones[tone];
  const [first, second] = team.name.split(" ");
  const letters = second ? first.slice(0, 1) + second.slice(0, 1) : first.slice(0, 2);

  return (
    <View
      className={`items-center justify-center overflow-hidden ${box}`}
      style={{ width: size, height: size, borderRadius: size * 0.29 }}
    >
      {uri ? (
        <Image source={{ uri }} className="h-full w-full" />
      ) : (
        <Text
          className={`font-heading ${text}`}
          style={{ fontSize: size * 0.4, lineHeight: size * 0.6 }}
        >
          {letters.toLocaleUpperCase("az")}
        </Text>
      )}
    </View>
  );
}
