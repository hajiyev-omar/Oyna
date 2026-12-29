import * as ImagePicker from "expo-image-picker";

// undefined when the player has not allowed the camera or has closed it.
export async function takePhoto() {
  const { granted } = await ImagePicker.requestCameraPermissionsAsync();
  if (!granted) return undefined;
  const result = await ImagePicker.launchCameraAsync({
    cameraType: ImagePicker.CameraType.front,
    allowsEditing: true,
    aspect: [1, 1],
    quality: 0.7,
  });
  return result.canceled ? undefined : result.assets[0];
}
