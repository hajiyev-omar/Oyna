import type { SerializedError } from "@reduxjs/toolkit";
import { useTranslation } from "react-i18next";
import type { ApiError } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";

// The error and the names of the fields it is about.
export function FormError({ error }: { error?: ApiError | SerializedError }) {
  const { t } = useTranslation();
  if (!error) return null;

  const fields = "status" in error ? error.data?.fields : undefined;

  return (
    <div className="rounded-xl bg-danger-bg px-3.5 py-3">
      <ErrorText error={error} />
      {fields && (
        <p className="text-sm font-semibold text-danger-strong">
          {fields.map((f) => t(`admin.championships.fields.${f}`)).join(", ")}
        </p>
      )}
    </div>
  );
}
