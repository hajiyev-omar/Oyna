import type { AxiosRequestConfig } from "axios";
import type { ApiResult } from "./types";

const maxSize = 10 * 1024 * 1024;

type Send = (config: AxiosRequestConfig) => ApiResult | PromiseLike<ApiResult>;

// A big file is refused here, so nobody waits for it to be sent.
export async function uploadFile(
  send: Send,
  file: File,
  config: AxiosRequestConfig,
): Promise<ApiResult> {
  if (file.size > maxSize)
    return { error: { status: 400, data: { code: "Fields.FileTooLarge" } } };

  const data = new FormData();
  data.append("file", file);
  return send({ ...config, data, timeout: 120_000 });
}
