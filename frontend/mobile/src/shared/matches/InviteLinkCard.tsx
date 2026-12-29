import { setStringAsync } from "expo-clipboard";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, Pressable, Share, Text, View } from "react-native";
import { useGetInviteLinkQuery } from "@/shared/api/matchesApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";

interface Props {
  matchId: string;
  // The day, the hour and the field, for the message.
  place: string;
}

export function InviteLinkCard({ matchId, place }: Props) {
  const { t } = useTranslation();
  const { data: link, error, refetch } = useGetInviteLinkQuery(matchId);
  const [isCopied, setIsCopied] = useState(false);

  useEffect(() => {
    if (!isCopied) return;
    const timer = setTimeout(() => setIsCopied(false), 2000);
    return () => clearTimeout(timer);
  }, [isCopied]);

  if (error) {
    return (
      <View className="gap-3">
        <ErrorText error={error} />
        <Button title={t("common.retry")} onPress={refetch} />
      </View>
    );
  }
  if (!link) return <ActivityIndicator color="#187a41" className="py-6" />;

  async function copy(url: string) {
    // The browser can refuse, then the button just does not change.
    setIsCopied(await setStringAsync(url).catch(() => false));
  }

  function share({ url, code }: { url: string; code: string }) {
    // A closed share window is not an error, and some browsers have none.
    Share.share({ message: t("invite.message", { place, url, code }) }).catch(() => {});
  }

  return (
    <>
      <View className="gap-2.5 rounded-2xl bg-ink p-4">
        <Text className="font-body text-sm text-[#c9d6cf]">{t("invite.byLink")}</Text>
        <View className="flex-row items-center justify-between gap-2">
          <Text
            selectable
            numberOfLines={1}
            adjustsFontSizeToFit
            className="flex-1 font-body-bold text-base text-surface"
          >
            {link.url.replace("https://", "")}
          </Text>
          <Pressable
            accessibilityRole="button"
            hitSlop={2}
            onPress={() => copy(link.url)}
            className="h-10 flex-row items-center gap-2 rounded-xl bg-lime px-4 active:opacity-80"
          >
            <Icon name={isCopied ? "check" : "link"} size={18} />
            <Text className="font-body-bold text-sm text-ink">
              {t(isCopied ? "invite.copied" : "invite.copy")}
            </Text>
          </Pressable>
        </View>
        <Text className="font-body text-sm text-[#c9d6cf]">{t("invite.linkHint")}</Text>
      </View>
      <Button
        variant="outline"
        icon="share"
        title={t("invite.share")}
        onPress={() => share(link)}
      />
    </>
  );
}
