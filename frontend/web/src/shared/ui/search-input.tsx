import { Search } from "lucide-react";

interface Props {
  placeholder: string;
  value: string;
  onChange: (value: string) => void;
}

export function SearchInput({ placeholder, value, onChange }: Props) {
  return (
    <label className="flex h-11 items-center gap-3 rounded-xl border bg-surface px-4 focus-within:border-brand">
      <Search className="size-4.5 shrink-0" />
      <input
        type="search"
        aria-label={placeholder}
        placeholder={placeholder}
        maxLength={100}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        className="min-w-0 flex-1 bg-transparent text-base outline-none placeholder:text-text-secondary"
      />
    </label>
  );
}
