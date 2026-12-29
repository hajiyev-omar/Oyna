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
