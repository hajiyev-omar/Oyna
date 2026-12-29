import { SymbolView, type SymbolViewProps } from "expo-symbols";

const icons = {
  back: { ios: "chevron.left", android: "chevron_left", web: "chevron_left" },
  down: { ios: "chevron.down", android: "keyboard_arrow_down", web: "keyboard_arrow_down" },
  camera: { ios: "camera", android: "photo_camera", web: "photo_camera" },
  location: { ios: "mappin.and.ellipse", android: "location_on", web: "location_on" },
  bell: { ios: "bell", android: "notifications", web: "notifications" },
  info: { ios: "info.circle", android: "info", web: "info" },
  clock: { ios: "clock", android: "schedule", web: "schedule" },
  lock: { ios: "lock", android: "lock", web: "lock" },
  close: { ios: "xmark", android: "close", web: "close" },
  filter: { ios: "line.3.horizontal.decrease", android: "filter_list", web: "filter_list" },
  map: { ios: "map", android: "map", web: "map" },
  list: { ios: "list.bullet", android: "format_list_bulleted", web: "format_list_bulleted" },
  search: { ios: "magnifyingglass", android: "search", web: "search" },
  calendar: { ios: "calendar", android: "event", web: "event" },
  field: { ios: "sportscourt", android: "stadium", web: "stadium" },
  share: { ios: "square.and.arrow.up", android: "ios_share", web: "ios_share" },
  qr: { ios: "qrcode", android: "qr_code_2", web: "qr_code_2" },
  forward: { ios: "chevron.right", android: "chevron_right", web: "chevron_right" },
  more: { ios: "ellipsis", android: "more_horiz", web: "more_horiz" },
  edit: { ios: "pencil", android: "edit", web: "edit" },
  add: { ios: "plus", android: "add", web: "add" },
  cancel: { ios: "xmark.circle", android: "cancel", web: "cancel" },
  link: { ios: "link", android: "link", web: "link" },
  check: { ios: "checkmark", android: "check", web: "check" },
  trophy: { ios: "trophy", android: "trophy", web: "trophy" },
  done: { ios: "checkmark.circle", android: "check_circle", web: "check_circle" },
  team: { ios: "person.2", android: "group", web: "group" },
  invite: { ios: "person.badge.plus", android: "person_add", web: "person_add" },
  refresh: { ios: "arrow.clockwise", android: "refresh", web: "refresh" },
  split: { ios: "arrow.left.arrow.right", android: "swap_horiz", web: "swap_horiz" },
  sun: { ios: "sun.max", android: "light_mode", web: "light_mode" },
  building: { ios: "building.2", android: "apartment", web: "apartment" },
  exit: { ios: "rectangle.portrait.and.arrow.right", android: "logout", web: "logout" },
  scan: { ios: "qrcode.viewfinder", android: "qr_code_scanner", web: "qr_code_scanner" },
  torch: { ios: "flashlight.on.fill", android: "flashlight_on", web: "flashlight_on" },
  offline: { ios: "wifi.slash", android: "wifi_off", web: "wifi_off" },
  upload: { ios: "square.and.arrow.up", android: "upload", web: "upload" },
  video: { ios: "video", android: "videocam", web: "videocam" },
  image: { ios: "photo", android: "image", web: "image" },
  settings: { ios: "gearshape", android: "settings", web: "settings" },
  phone: { ios: "phone", android: "call", web: "call" },
  language: { ios: "globe", android: "language", web: "language" },
  chart: { ios: "chart.bar", android: "bar_chart", web: "bar_chart" },
  ball: { ios: "soccerball", android: "sports_soccer", web: "sports_soccer" },
  message: { ios: "bubble.left", android: "chat_bubble", web: "chat_bubble" },
  heart: { ios: "heart", android: "favorite", web: "favorite" },
  reply: { ios: "arrowshape.turn.up.left", android: "reply", web: "reply" },
  flag: { ios: "flag", android: "flag", web: "flag" },
  hidden: { ios: "eye.slash", android: "visibility_off", web: "visibility_off" },
  person: { ios: "person", android: "person", web: "person" },
} satisfies Record<string, SymbolViewProps["name"]>;

export type IconName = keyof typeof icons;

interface Props {
  name: IconName;
  size?: number;
  color?: string;
}

export function Icon({ name, size = 22, color = "#0f2a1f" }: Props) {
  return <SymbolView name={icons[name]} size={size} tintColor={color} />;
}
