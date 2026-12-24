import type { ReactNode } from "react";

export function Panel({ title, badge, children }: { title: string; badge?: ReactNode; children: ReactNode }) {
  return (
    <section className="flex min-w-0 flex-col gap-1 rounded-2xl border bg-surface px-4 py-5 sm:px-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-lg leading-6 font-semibold">{title}</h2>
        {badge}
      </div>
      {children}
    </section>
  );
}
