import { baseApi } from "./baseApi";
import type { DocumentKind, PartnerApplication, PartnerForm } from "./types";
import { uploadFile } from "./uploadFile";

const url = "/field-applications/mine";

// The owner's side of a field application.
export const partnerApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    // null: there is no application yet.
    getMyApplication: build.query<PartnerApplication | null, void>({
      queryFn: async (_, _api, _options, send) => {
        const { data, error } = await send({ url });
        if (error?.status === 404) return { data: null };
        if (error) return { error };
        return { data: data as PartnerApplication };
      },
      providesTags: ["MyApplication"],
    }),

    saveMyApplication: build.mutation<PartnerApplication, PartnerForm>({
      query: (data) => ({ url, method: "PUT", data }),
      invalidatesTags: ["MyApplication"],
    }),

    submitMyApplication: build.mutation<PartnerApplication, void>({
      query: () => ({
        url: `${url}/submit`,
        method: "POST",
        data: { contractAccepted: true },
      }),
      invalidatesTags: ["MyApplication"],
    }),

    uploadDocument: build.mutation<unknown, { kind: DocumentKind; file: File }>(
      {
        queryFn: ({ kind, file }, _api, _options, send) =>
          uploadFile(send, file, {
            url: `${url}/documents/${kind}`,
            method: "PUT",
          }),
        invalidatesTags: ["MyApplication"],
      },
    ),

    deleteDocument: build.mutation<void, DocumentKind>({
      query: (kind) => ({ url: `${url}/documents/${kind}`, method: "DELETE" }),
      invalidatesTags: ["MyApplication"],
    }),

    uploadPhoto: build.mutation<unknown, File>({
      queryFn: (file, _api, _options, send) =>
        uploadFile(send, file, { url: `${url}/photos`, method: "POST" }),
      invalidatesTags: ["MyApplication"],
    }),

    deletePhoto: build.mutation<void, string>({
      query: (id) => ({ url: `${url}/photos/${id}`, method: "DELETE" }),
      invalidatesTags: ["MyApplication"],
    }),
  }),
});

export const {
  useGetMyApplicationQuery,
  useSaveMyApplicationMutation,
  useSubmitMyApplicationMutation,
  useUploadDocumentMutation,
  useDeleteDocumentMutation,
  useUploadPhotoMutation,
  useDeletePhotoMutation,
} = partnerApi;
