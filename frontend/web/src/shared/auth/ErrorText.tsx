import type { SerializedError } from "@reduxjs/toolkit";
import { useTranslation } from "react-i18next";
import type { ApiError } from "@/shared/api/types";

export function ErrorText({ error }: { error?: ApiError | SerializedError }) {
  const { t } = useTranslation();
  if (!error) return null;

  let key = "errors.Client.Unknown";
  let attemptsLeft: number | undefined;
  let needed: number | undefined;

  if ("status" in error) {
    if (error.status === null) key = "errors.Client.Network";
    if (error.status === 429) key = "errors.Client.TooManyRequests";
    if (error.data?.code) key = `errors.${error.data.code}`;
    attemptsLeft = error.data?.attemptsLeft;
    needed = error.data?.needed;
  }

  return (
    <p role="alert" className="text-sm text-danger">
      {t([key, "errors.Client.Unknown"], { count: attemptsLeft, needed })}
    </p>
  );
}
