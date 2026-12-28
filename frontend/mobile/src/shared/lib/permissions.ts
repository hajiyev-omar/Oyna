import * as Location from "expo-location";
import {
  AndroidImportance,
  requestPermissionsAsync,
  setNotificationChannelAsync,
} from "expo-notifications";
import { Platform } from "react-native";

export async function askLocation() {
  await Location.requestForegroundPermissionsAsync();
}

// undefined when the player has not allowed it.
export async function getLocation() {
  const { granted } = await Location.getForegroundPermissionsAsync();
  if (!granted) return undefined;

  const { coords } =
    (await Location.getLastKnownPositionAsync()) ?? (await Location.getCurrentPositionAsync());
  // About 100 meters: enough for the distance, and the server does not learn the exact place.
  return { latitude: round(coords.latitude), longitude: round(coords.longitude) };
}

const round = (degrees: number) => Math.round(degrees * 1000) / 1000;

export async function askNotifications() {
  // Android shows the question only when the app has a notification channel.
  if (Platform.OS === "android") {
    await setNotificationChannelAsync("default", {
      name: "Oyna",
      importance: AndroidImportance.DEFAULT,
    });
  }
  await requestPermissionsAsync();
}
