import { Bar, BarChart, Rectangle, ResponsiveContainer, XAxis, YAxis, type BarShapeProps } from "recharts";

interface Day {
  day: number;
  count: number;
  isToday: boolean;
}

function DayBar(props: BarShapeProps) {
  const color = props.payload.isToday ? "var(--color-brand-muted)" : "var(--color-brand)";
  return <Rectangle {...props} fill={color} />;
}

export function DailyChart({ days }: { days: Day[] }) {
  return (
    <div className="mt-3 h-57.5">
      <ResponsiveContainer width="100%" height="100%">
        <BarChart data={days} margin={{ top: 0, right: 0, bottom: 0, left: 0 }}>
          <XAxis
            dataKey="day"
            axisLine={false}
            tickLine={false}
            tick={{ fontSize: 11, fill: "var(--color-text-secondary)" }}
            height={24}
          />
          <YAxis hide domain={[0, "dataMax"]} />
          <Bar dataKey="count" maxBarSize={28} radius={[6, 6, 0, 0]} shape={DayBar} />
        </BarChart>
      </ResponsiveContainer>
    </div>
  );
}
