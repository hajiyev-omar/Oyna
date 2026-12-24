export function PitchPhoto() {
  return (
    <div className="flex h-22.5 items-center justify-center rounded-[10px] bg-brand">
      <svg
        aria-hidden
        viewBox="0 0 120 52"
        className="h-13 max-w-full fill-none stroke-white/50"
      >
        <rect x="0.5" y="0.5" width="119" height="51" />
        <path d="M60 0v52M0 13h15v26H0M120 13h-15v26h15" />
        <circle cx="60" cy="26" r="9" />
      </svg>
    </div>
  );
}
