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
