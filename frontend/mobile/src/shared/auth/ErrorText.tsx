import type { SerializedError } from "@reduxjs/toolkit";
import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { useTranslation } from "react-i18next";
import { Text } from "react-native";
import type { Problem } from "@/shared/api/types";
import { Note } from "@/shared/ui/Note";

export function ErrorText({ error }: { error?: FetchBaseQueryError | SerializedError }) {
  const { t } = useTranslation();
  if (!error) return null;

  let key = "errors.Client.Unknown";
  let left: number | undefined;

  if ("status" in error) {
    if (error.status === "FETCH_ERROR" || error.status === "TIMEOUT_ERROR") {
      key = "errors.Client.Network";
    }
    const problem = error.data as Problem | undefined;
    if (problem?.code) key = `errors.${problem.code}`;
    left = problem?.attemptsLeft;
  }

  const text = t([key, "errors.Client.Unknown"], { left });
  if ("status" in error && error.status === 429) return <Note tone="warning">{text}</Note>;

  return (
    <Text accessibilityRole="alert" className="font-body-bold text-sm text-danger">
      {text}
    </Text>
  );
}
