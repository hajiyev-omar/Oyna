import type { SerializedError } from "@reduxjs/toolkit";
import { useTranslation } from "react-i18next";
import type { ApiError } from "@/shared/api/types";
import { ErrorText } from "./ErrorText";

// The error and the parts of the application that are still empty.
export function MissingError({
  error,
  labels,
}: {
  error?: ApiError | SerializedError;
  // Where the names of the parts are in the translations
  labels: "owner.application.fields" | "company.fields";
}) {
  const { t } = useTranslation();
  if (!error) return null;

  const missing = "status" in error ? error.data?.missing : undefined;
  // The point on the map is two values for the server and one for the owner.
  const names = missing?.filter((name) => name !== "longitude");

  return (
    <div className="rounded-xl bg-danger-bg px-3.5 py-3">
      <ErrorText error={error} />
      {names && (
        <p className="text-sm font-semibold text-danger-strong">
          {names.map((name) => t(`${labels}.${name}`)).join(", ")}
        </p>
      )}
    </div>
  );
}
