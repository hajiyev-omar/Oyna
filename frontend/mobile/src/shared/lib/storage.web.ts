// The browser has no protected storage, so values live in memory until the page is reloaded.
// Only for looking at the app during development.
const values = new Map<string, string>();

export const getItem = (key: string) => values.get(key) ?? null;
export const setItem = (key: string, value: string) => {
  values.set(key, value);
};

export const getItemAsync = async (key: string) => getItem(key);
export const setItemAsync = async (key: string, value: string) => setItem(key, value);
export const deleteItemAsync = async (key: string) => {
  values.delete(key);
};
