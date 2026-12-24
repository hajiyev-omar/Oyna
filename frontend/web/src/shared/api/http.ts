import axios, { type AxiosError, type AxiosRequestConfig } from "axios";
import type { ApiError } from "./types";

const http = axios.create({
  baseURL: `${import.meta.env.VITE_API_URL}/api/v1`,
  withCredentials: true,
  timeout: 30000,
  headers: { "X-Requested-With": "oyna-web" },
});

type Result = { data: unknown; error?: undefined } | { data?: undefined; error: ApiError };

export async function sendRequest(config: AxiosRequestConfig, token?: string | null): Promise<Result> {
  const headers = token ? { Authorization: `Bearer ${token}` } : {};
  try {
    const response = await http.request({ ...config, headers });
    return { data: response.data };
  } catch (e) {
    const { response } = e as AxiosError<ApiError["data"]>;
    return { error: { status: response?.status ?? null, data: response?.data } };
  }
}
