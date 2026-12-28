import type { ReactNode } from "react";
import { LanguageSwitcher } from "./language-switcher";
import { Logo } from "./logo";
import { ThemeSwitcher } from "./theme-switcher";

// The top of a page without a menu.
export function SimpleHeader({ children }: { children?: ReactNode }) {
  return (
    <header className="flex flex-wrap items-center justify-between gap-x-4 gap-y-3 border-b bg-surface px-4 py-5 sm:px-10">
      <Logo />
      <div className="flex flex-wrap items-center gap-2.5">
        {children}
        <ThemeSwitcher />
        <LanguageSwitcher />
      </div>
    </header>
  );
}
