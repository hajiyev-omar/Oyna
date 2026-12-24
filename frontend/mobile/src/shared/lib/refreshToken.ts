import { deleteItemAsync, getItemAsync, setItemAsync } from "./storage";

const KEY = "refreshToken";

export const getRefreshToken = () => getItemAsync(KEY);
export const saveRefreshToken = (token: string) => setItemAsync(KEY, token);
export const deleteRefreshToken = () => deleteItemAsync(KEY);
