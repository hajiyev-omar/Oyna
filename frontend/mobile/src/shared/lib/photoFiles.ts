import { Directory, File, Paths } from "expo-file-system";

// Photos of players for the scanner without internet, in the closed folder of the app.
// The browser uses photoFiles.web.ts instead.
const getFolder = () => new Directory(Paths.cache, "entry-photos");
const getFile = (name: string) => new File(getFolder(), name);

export const hasPhotoFile = (name: string) => getFile(name).exists;

export async function readPhotoFile(name: string) {
  const file = getFile(name);
  return file.exists ? file.text() : undefined;
}

export async function savePhotoFile(name: string, dataUrl: string) {
  const folder = getFolder();
  if (!folder.exists) folder.create({ intermediates: true });
  await getFile(name).write(dataUrl);
}

export function deletePhotoFiles() {
  const folder = getFolder();
  if (folder.exists) folder.delete();
}
