import { useEffect, useRef } from "react";

interface Props {
  html: string;
  onMessage: (message: string) => void;
}

export function MapPage({ html, onMessage }: Props) {
  const frame = useRef<HTMLIFrameElement>(null);

  useEffect(() => {
    function receive(event: MessageEvent) {
      if (event.source === frame.current?.contentWindow) onMessage(event.data);
    }
    window.addEventListener("message", receive);
    return () => window.removeEventListener("message", receive);
  }, [onMessage]);

  return (
    <iframe
      ref={frame}
      title="map"
      sandbox="allow-scripts"
      srcDoc={html}
      style={{ flex: 1, border: 0 }}
    />
  );
}
