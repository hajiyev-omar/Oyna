import * as ImagePicker from "expo-image-picker";

// Photos and videos from the gallery. An empty list when the player has closed it.
export async function pickFiles(limit: number) {
  const result = await ImagePicker.launchImageLibraryAsync({
    mediaTypes: ["images", "videos"],
    allowsMultipleSelection: true,
    selectionLimit: limit,
    // The server takes only JPEG and PNG. Below 1 the phone makes a JPEG from other formats.
    quality: 0.8,
    preferredAssetRepresentationMode:
      ImagePicker.UIImagePickerPreferredAssetRepresentationMode.Compatible,
  });
  return result.canceled ? [] : result.assets;
}

// A square picture from the gallery: the phone lets the player cut it. undefined when it was closed.
export async function pickLogo() {
  const result = await ImagePicker.launchImageLibraryAsync({
    mediaTypes: ["images"],
    allowsEditing: true,
    aspect: [1, 1],
    quality: 0.8,
  });
  return result.canceled ? undefined : result.assets[0];
}
