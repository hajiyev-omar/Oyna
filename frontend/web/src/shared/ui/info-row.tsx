export function InfoRow({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex justify-between gap-3 border-b border-surface-muted py-2.5 text-sm last:border-b-0">
      <span className="text-text-secondary">{label}</span>
      <span className="text-right font-semibold">{value}</span>
    </div>
  );
}
