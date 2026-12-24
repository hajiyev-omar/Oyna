import type { ReactNode } from "react";

interface Props {
  columns: string[];
  children: ReactNode;
}

export function Table({ columns, children }: Props) {
  return (
    <div className="overflow-x-auto rounded-2xl border bg-surface">
      <table className="w-full min-w-180 text-left text-sm whitespace-nowrap [&_tbody_tr]:border-t [&_td]:px-4 [&_td]:py-3">
        <thead className="text-xs text-text-secondary uppercase">
          <tr>
            {columns.map((column) => (
              <th key={column} className="px-4 py-2.5 font-semibold">
                {column}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>{children}</tbody>
      </table>
    </div>
  );
}
