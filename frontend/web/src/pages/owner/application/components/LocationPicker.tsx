import L from "leaflet";
import "leaflet/dist/leaflet.css";
import { useEffect, useRef } from "react";
import type { PartnerForm } from "@/shared/api/types";

interface Props {
  latitude: number | null;
  longitude: number | null;
  onChange: (point: Pick<PartnerForm, "latitude" | "longitude">) => void;
}

const baku: L.LatLngTuple = [40.4093, 49.8671];
// The server takes points only from here.
const area: L.LatLngBoundsLiteral = [
  [38, 44],
  [42, 51.5],
];
const pin = L.divIcon({
  className: "",
  html: '<div class="size-6 rounded-full border-6 border-brand bg-white shadow-md"></div>',
  iconSize: [24, 24],
});

export function LocationPicker({ latitude, longitude, onChange }: Props) {
  const boxRef = useRef<HTMLDivElement>(null);
  const mapRef = useRef<L.Map>(null);

  useEffect(() => {
    const map = L.map(boxRef.current!, {
      maxBounds: area,
      maxBoundsViscosity: 1,
      minZoom: 8,
      scrollWheelZoom: false,
    }).setView(baku, 11);
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
      maxZoom: 19,
      attribution: "© OpenStreetMap",
    }).addTo(map);
    map.on("click", (e) => onChange(toPoint(e.latlng)));
    mapRef.current = map;
    return () => {
      map.remove();
    };
  }, [onChange]);

  useEffect(() => {
    const map = mapRef.current;
    if (!map || latitude === null || longitude === null) return;

    const marker = L.marker([latitude, longitude], {
      icon: pin,
      draggable: true,
    }).addTo(map);
    marker.on("dragend", () => onChange(toPoint(marker.getLatLng())));
    if (!map.getBounds().contains([latitude, longitude]))
      map.setView([latitude, longitude]);
    return () => {
      marker.remove();
    };
  }, [latitude, longitude, onChange]);

  return <div ref={boxRef} className="isolate h-65 rounded-xl border" />;
}

function toPoint({ lat, lng }: L.LatLng) {
  return { latitude: round(lat), longitude: round(lng) };
}

// About 10 cm
function round(value: number) {
  return Math.round(value * 1e6) / 1e6;
}
