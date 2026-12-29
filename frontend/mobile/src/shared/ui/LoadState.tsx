import type { SerializedError } from "@reduxjs/toolkit";
import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { useTranslation } from "react-i18next";
import { ActivityIndicator, View } from "react-native";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Button } from "./Button";
import { goBack } from "./ScreenHeader";

interface Props {
  error?: FetchBaseQueryError | SerializedError;
  onRetry: () => void;
}

// A whole screen while its data is loading or could not be loaded.
export function LoadState({ error, onRetry }: Props) {
  const { t } = useTranslation();

  return (
    <View className="flex-1 justify-center gap-4 bg-background px-5">
      {error ? (
        <>
          <ErrorText error={error} />
          <Button title={t("common.retry")} onPress={onRetry} />
          <Button variant="text" title={t("common.back")} onPress={goBack} />
        </>
      ) : (
        <ActivityIndicator color="#187a41" />
      )}
    </View>
  );
}
