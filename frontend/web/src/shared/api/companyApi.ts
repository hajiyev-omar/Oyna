import { baseApi } from "./baseApi";
import type { CompanyApplication, CompanyForm } from "./types";
import { uploadFile } from "./uploadFile";

const url = "/company-applications/mine";

// The company's side of its application.
export const companyApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    // null: there is no application yet.
    getMyCompanyApplication: build.query<CompanyApplication | null, void>({
      queryFn: async (_, _api, _options, send) => {
        const { data, error } = await send({ url });
        if (error?.status === 404) return { data: null };
        if (error) return { error };
        return { data: data as CompanyApplication };
      },
      providesTags: ["MyCompanyApplication"],
    }),

    saveMyCompanyApplication: build.mutation<CompanyApplication, CompanyForm>({
      query: (data) => ({ url, method: "PUT", data }),
      invalidatesTags: ["MyCompanyApplication"],
    }),

    uploadCompanyDocument: build.mutation<unknown, File>({
      queryFn: (file, _api, _options, send) =>
        uploadFile(send, file, {
          url: `${url}/documents/Registration`,
          method: "PUT",
        }),
      invalidatesTags: ["MyCompanyApplication"],
    }),

    submitMyCompanyApplication: build.mutation<CompanyApplication, void>({
      query: () => ({ url: `${url}/submit`, method: "POST" }),
      invalidatesTags: ["MyCompanyApplication"],
    }),
  }),
});

export const {
  useGetMyCompanyApplicationQuery,
  useSaveMyCompanyApplicationMutation,
  useUploadCompanyDocumentMutation,
  useSubmitMyCompanyApplicationMutation,
} = companyApi;
