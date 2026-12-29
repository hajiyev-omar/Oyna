// The browser has no folder of the app, so photos live in memory. Only for looking at the app during development.
const files = new Map<string, string>();

export const hasPhotoFile = (name: string) => files.has(name);
export const readPhotoFile = async (name: string) => files.get(name);
export const savePhotoFile = async (name: string, dataUrl: string) => {
  files.set(name, dataUrl);
};
export const deletePhotoFiles = () => files.clear();
