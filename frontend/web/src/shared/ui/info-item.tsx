import type { ReactNode } from "react";

interface Props {
  label: string;
  children: ReactNode;
}

export function InfoItem({ label, children }: Props) {
  return (
    <div className="flex flex-col gap-0.5">
      <span className="text-[13px] text-text-secondary">{label}</span>
      <span className="text-[15px] font-semibold">{children}</span>
    </div>
  );
}
