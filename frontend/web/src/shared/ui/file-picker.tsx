import type { SerializedError } from "@reduxjs/toolkit";
import { Upload } from "lucide-react";
import { useTranslation } from "react-i18next";
import type { ApiError } from "@/shared/api/types";
import { ErrorText } from "@/shared/auth/ErrorText";
import { cn } from "@/shared/lib/utils";

interface Props {
  title: string;
  text: string;
  accept: string;
  isLoading: boolean;
  error?: ApiError | SerializedError;
  onPick: (file: File) => void;
}

export function FilePicker({
  title,
  text,
  accept,
  isLoading,
  error,
  onPick,
}: Props) {
  const { t } = useTranslation();

  return (
    <label
      className={cn(
        "flex cursor-pointer items-center gap-3 rounded-xl border border-dashed border-input-strong px-4 py-3.5 focus-within:ring-1 focus-within:ring-brand",
        error && "border-danger bg-danger-bg",
      )}
    >
      <span className="flex size-10 shrink-0 items-center justify-center rounded-[10px] bg-surface-muted">
        <Upload className="size-5" />
      </span>
      <span className="flex min-w-0 flex-1 flex-col">
        <span className="text-[15px] font-semibold">{title}</span>
        {error ? (
          <ErrorText error={error} />
        ) : (
          <span className="text-[13px] text-text-secondary">{text}</span>
        )}
      </span>
      <span className="text-sm font-semibold text-brand-pressed">
        {t(isLoading ? "common.uploading" : "common.chooseFile")}
      </span>
      <input
        type="file"
        aria-label={title}
        accept={accept}
        disabled={isLoading}
        className="sr-only"
        onChange={(e) => {
          const file = e.target.files?.[0];
          if (file) onPick(file);
          // The same file can be chosen again after an error.
          e.target.value = "";
        }}
      />
    </label>
  );
}
