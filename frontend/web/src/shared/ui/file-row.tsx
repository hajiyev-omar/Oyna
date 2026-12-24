import { FileText } from "lucide-react";
import type { ReactNode } from "react";

interface Props {
  title: string;
  fileName: string;
  children?: ReactNode;
}

export function FileRow({ title, fileName, children }: Props) {
  return (
    <div className="flex items-center gap-3 rounded-xl border px-4 py-3.5">
      <span className="flex size-10 shrink-0 items-center justify-center rounded-[10px] bg-brand-soft text-brand">
        <FileText className="size-5" />
      </span>
      <div className="flex min-w-0 flex-1 flex-col">
        <span className="text-[15px] font-semibold">{title}</span>
        <span className="truncate text-[13px] text-text-secondary">
          {fileName}
        </span>
      </div>
      {children}
    </div>
  );
}
