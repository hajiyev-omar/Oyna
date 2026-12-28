import type { ReactNode } from "react";
import { Link } from "react-router";
import { cn } from "@/shared/lib/utils";

const variants = {
  primary: "bg-ink text-lime",
  outline: "border border-foreground bg-surface",
  success: "bg-brand text-white",
  danger: "bg-danger text-white",
  dangerOutline: "border border-danger bg-surface text-danger-strong",
};

interface Props {
  children: ReactNode;
  variant?: keyof typeof variants;
  to?: string;
  type?: "button" | "submit";
  disabled?: boolean;
  onClick?: () => void;
}

export function SmallButton({
  variant = "primary",
  to,
  type = "button",
  ...props
}: Props) {
  const className = cn(
    "inline-flex h-9 shrink-0 items-center gap-2 rounded-[10px] px-4 text-[13px] font-semibold whitespace-nowrap disabled:opacity-50 pointer-coarse:h-11",
    variants[variant],
  );

  if (to)
    return (
      <Link to={to} className={className}>
        {props.children}
      </Link>
    );
  return <button type={type} className={className} {...props} />;
}
