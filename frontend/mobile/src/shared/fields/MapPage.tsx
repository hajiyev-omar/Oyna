import { WebView } from "react-native-webview";
import { API_URL } from "@/shared/lib/apiUrl";

interface Props {
  html: string;
  onMessage: (message: string) => void;
}

// The browser uses MapPage.web.tsx instead.
export function MapPage({ html, onMessage }: Props) {
  return (
    <WebView
      // OpenStreetMap gives pictures only to pages that have an address.
      source={{ html, baseUrl: API_URL }}
      onMessage={(event) => onMessage(event.nativeEvent.data)}
      style={{ flex: 1, backgroundColor: "#e4eae0" }}
    />
  );
}
