interface Props {
  name: string;
  title: string;
  text: string;
  checked: boolean;
  onChange: () => void;
}

export function RadioCard({ name, title, text, checked, onChange }: Props) {
  return (
    <label className="flex cursor-pointer items-center gap-3 rounded-xl border px-4 py-3 text-sm has-checked:border-brand">
      <input
        type="radio"
        name={name}
        checked={checked}
        onChange={onChange}
        className="size-5 shrink-0 accent-brand"
      />
      <span>
        <span className="block font-semibold">{title}</span>
        <span className="text-xs text-text-secondary">{text}</span>
      </span>
    </label>
  );
}
