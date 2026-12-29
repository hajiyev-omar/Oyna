import type { MapPoint } from "@/shared/api/fieldsApi";

interface Place {
  latitude?: number;
  longitude?: number;
}

// The map is a small web page with Leaflet. The phone shows it in a WebView, the browser in an iframe.
// The page chooses the first point by itself and sends the id of every chosen complex to the app.
export function mapHtml(points: MapPoint[], { latitude, longitude }: Place) {
  const pins = points.map((point) => ({
    id: point.complexId,
    place: [point.latitude, point.longitude],
    price: point.priceFromMinor / 100,
  }));
  const me = latitude !== undefined && longitude !== undefined ? [latitude, longitude] : null;

  return `<!DOCTYPE html>
<html>
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, user-scalable=no">
<link rel="stylesheet" href="https://unpkg.com/leaflet@1.9.4/dist/leaflet.css"
  integrity="sha256-p4NxAoJBhIIN+hmNHrzRCf9tD/miZyoHS5obTRR9BMY=" crossorigin="">
<script src="https://unpkg.com/leaflet@1.9.4/dist/leaflet.js"
  integrity="sha256-20nQCchB9co0qIjJZRGuk2/Z9VM+kNiyxNV1lvTlZBo=" crossorigin=""></script>
<style>
  html, body, #map { height: 100%; margin: 0; background: #e4eae0; }
  /* Under the search and the chips of the app. */
  .leaflet-top { top: 170px; }
  .pin { width: max-content; padding: 6px; transform: translate(-50%, -50%); }
  .pin span { display: block; padding: 0 10px; border-radius: 16px; background: #fcfdfb; color: #0f2a1f;
    font: 600 14px/32px Inter, sans-serif; box-shadow: 0 1px 4px rgba(15, 42, 31, 0.3); }
  .chosen .pin span { background: #0f2a1f; color: #b8e94a; }
</style>
</head>
<body>
<div id="map"></div>
<script>
  const pins = ${JSON.stringify(pins)};
  const me = ${JSON.stringify(me)};
  const map = L.map("map", { zoomControl: false }).setView([40.4093, 49.8671], 11);
  map.attributionControl.setPosition("topright").setPrefix(false);
  L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
    maxZoom: 19,
    attribution: "© OpenStreetMap",
  }).addTo(map);

  function send(id) {
    if (window.ReactNativeWebView) window.ReactNativeWebView.postMessage(id);
    else window.parent.postMessage(id, "*");
  }

  let chosen;
  function choose(marker, id) {
    chosen?.getElement().classList.remove("chosen");
    chosen?.setZIndexOffset(0);
    chosen = marker;
    chosen.getElement().classList.add("chosen");
    chosen.setZIndexOffset(1000);
    send(id);
  }

  const markers = pins.map(({ id, place, price }) => {
    const html = '<div class="pin"><span>' + price + " AZN</span></div>";
    const icon = L.divIcon({ className: "", html, iconSize: [0, 0] });
    const marker = L.marker(place, { icon }).addTo(map);
    return marker.on("click", () => choose(marker, id));
  });

  if (me) {
    L.circleMarker(me, { radius: 9, color: "#fcfdfb", weight: 3, fillColor: "#187a41", fillOpacity: 1 })
      .addTo(map);
  }

  if (pins.length) {
    choose(markers[0], pins[0].id);
    // The search covers the top of the map and the card covers the bottom.
    map.fitBounds(pins.map((pin) => pin.place), {
      maxZoom: 15,
      paddingTopLeft: [50, 190],
      paddingBottomRight: [50, 200],
    });
  }
</script>
</body>
</html>`;
}
