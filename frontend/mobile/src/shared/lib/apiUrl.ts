import Constants from "expo-constants";

// In development the API runs on the same computer as Expo, so we take its address from there.
const computer = Constants.expoConfig?.hostUri?.split(":")[0] ?? "localhost";

export const API_URL = process.env.EXPO_PUBLIC_API_URL ?? `http://${computer}:5010`;
