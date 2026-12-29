import { deleteItemAsync, getItemAsync, setItemAsync } from "./storage";

// The protected storage can refuse a value over 2048 bytes, so a long text is cut into parts.
const PART = 900;

const partKey = (key: string, version: string, index: number) => `${key}.${version}.${index}`;

async function getParts(key: string) {
  const [version, count] = ((await getItemAsync(key)) ?? "").split(":");
  return version ? { version, count: Number(count) } : undefined;
}

async function deleteParts(key: string, parts: { version: string; count: number }) {
  for (let i = 0; i < parts.count; i++) await deleteItemAsync(partKey(key, parts.version, i));
}

export async function getBigItem(key: string) {
  const parts = await getParts(key);
  if (!parts) return null;
  const texts = await Promise.all(
    Array.from({ length: parts.count }, (_, i) => getItemAsync(partKey(key, parts.version, i))),
  );
  return texts.includes(null) ? null : texts.join("");
}

// The new parts are written next to the old ones: if the app is closed in the middle, the old text is still whole.
export async function setBigItem(key: string, value: string) {
  const old = await getParts(key);
  const version = old?.version === "a" ? "b" : "a";
  const count = Math.ceil(value.length / PART);
  for (let i = 0; i < count; i++) {
    await setItemAsync(partKey(key, version, i), value.slice(i * PART, (i + 1) * PART));
  }
  await setItemAsync(key, `${version}:${count}`);
  if (old) await deleteParts(key, old);
}

export async function deleteBigItem(key: string) {
  const old = await getParts(key);
  if (!old) return;
  await deleteItemAsync(key);
  await deleteParts(key, old);
}
