import { useGetFieldRequestFileQuery } from "@/shared/api/fieldRequestsApi";

interface Props {
  requestId: string;
  fileId: string;
  name: string;
}

export function RequestPhoto({ requestId, fileId, name }: Props) {
  const { data: src } = useGetFieldRequestFileQuery({ id: requestId, fileId });

  if (!src) return <div className="h-22.5 rounded-[10px] bg-surface-muted" />;

  return (
    <a href={src} target="_blank" rel="noreferrer">
      <img
        src={src}
        alt={name}
        className="h-22.5 w-full rounded-[10px] object-cover"
      />
    </a>
  );
}
