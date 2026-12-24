export function Logo({ large }: { large?: boolean }) {
  if (large) {
    return (
      <div className="flex items-center gap-2.5">
        <div className="flex size-9 items-center justify-center rounded-[10px] bg-ink">
          <div className="size-3.75 rounded-full border-3 border-lime" />
        </div>
        <span className="font-heading text-[27px] leading-none font-semibold">Oyna</span>
      </div>
    );
  }

  return (
    <div className="flex items-center gap-2.5">
      <div className="flex size-8 items-center justify-center rounded-[9px] bg-brand">
        <div className="size-3.25 rounded-full border-2 border-lime" />
      </div>
      <span className="font-heading text-2xl leading-none font-semibold">Oyna</span>
    </div>
  );
}
