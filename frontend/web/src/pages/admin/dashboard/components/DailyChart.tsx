export interface Day {
  day: number;
  height: number;
  isToday: boolean;
}

export function DailyChart({ days }: { days: Day[] }) {
  return (
    <div className="mt-3 flex h-57.5 gap-1 sm:gap-2">
      {days.map((item) => (
        <div key={item.day} className="flex min-w-0 flex-1 flex-col items-center gap-1.5">
          <div className="flex w-full flex-1 items-end justify-center">
            <div
              className={`w-full max-w-7 rounded-t-md ${item.isToday ? "bg-brand-muted" : "bg-brand"}`}
              style={{ height: `${item.height}%` }}
            />
          </div>
          <span className="text-[11px] leading-3.5 text-text-secondary">{item.day}</span>
        </div>
      ))}
    </div>
  );
}
