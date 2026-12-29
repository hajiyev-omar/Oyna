import type { ImagePickerAsset } from "expo-image-picker";
import { useState } from "react";
import type { Dispute } from "@/shared/api/resultsApi";
import { pickFiles } from "@/shared/lib/pickFiles";

const MAX_PHOTOS = 3;
const MAX_VIDEOS = 1;
const MB = 1024 * 1024;

export const isVideo = (asset: ImagePickerAsset) =>
  asset.type === "video" || !!asset.mimeType?.startsWith("video/");

type FileError = "FileTooLarge" | "TooManyFiles";

// Files that are chosen but not sent yet. The limits are the same as on the server.
export function useDisputeFiles(sent: Dispute["files"]) {
  const [files, setFiles] = useState<ImagePickerAsset[]>([]);
  const [error, setError] = useState<FileError>();

  async function add() {
    const picked = await pickFiles(MAX_PHOTOS + MAX_VIDEOS);
    if (picked.length === 0) return;

    let videos = sent.filter(({ contentType }) => contentType.startsWith("video/")).length;
    let photos = sent.length - videos;
    for (const file of files) {
      if (isVideo(file)) videos++;
      else photos++;
    }

    const added: ImagePickerAsset[] = [];
    let problem: FileError | undefined;
    for (const file of picked) {
      const video = isVideo(file);
      if ((file.fileSize ?? 0) > (video ? 50 : 10) * MB) {
        problem = "FileTooLarge";
      } else if (video ? videos >= MAX_VIDEOS : photos >= MAX_PHOTOS) {
        problem = "TooManyFiles";
      } else {
        added.push(file);
        if (video) videos++;
        else photos++;
      }
    }
    setError(problem);
    setFiles([...files, ...added]);
  }

  function remove(file: ImagePickerAsset) {
    setFiles((current) => current.filter((item) => item !== file));
    setError(undefined);
  }

  return { files, error, add, remove };
}
