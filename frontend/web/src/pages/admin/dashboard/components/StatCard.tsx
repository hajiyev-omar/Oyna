export function StatCard({ label, value, change }: { label: string; value: string; change: string }) {
  return (
    <div className="flex min-w-0 flex-col gap-1.5 rounded-2xl border bg-surface px-5 py-4.5">
      <span className="text-sm text-text-secondary">{label}</span>
      <div className="flex flex-wrap items-baseline gap-x-2.5">
        <span className="font-heading text-[30px] leading-9.5 font-semibold">{value}</span>
        <span className="text-[13px] font-semibold text-brand-pressed">{change}</span>
      </div>
    </div>
  );
}
