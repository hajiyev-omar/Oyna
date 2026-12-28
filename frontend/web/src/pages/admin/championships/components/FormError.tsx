import type { SerializedError } from "@reduxjs/toolkit";
import { useTranslation } from "react-i18next";
import type { ApiError } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";

// The error and the fields or the games it is about.
export function FormError({ error }: { error?: ApiError | SerializedError }) {
  const { t } = useTranslation();
  if (!error) return null;

  const data = "status" in error ? error.data : undefined;
  const fields = data?.fields;
  const games = data?.games;

  return (
    <div className="rounded-xl bg-danger-bg px-3.5 py-3">
      <ErrorText error={error} />
      {fields && (
        <p className="text-sm font-semibold text-danger-strong">
          {fields.map((f) => t(`admin.championships.fields.${f}`)).join(", ")}
        </p>
      )}
      {games && (
        <p className="text-sm font-semibold text-danger-strong">
          № {games.join(", ")}
        </p>
      )}
    </div>
  );
}
