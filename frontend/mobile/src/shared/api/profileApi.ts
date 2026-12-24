import { baseApi } from "./baseApi";

export const positions = ["goalkeeper", "defender", "midfielder", "forward"] as const;
export const experiences = ["sometimes", "weekly", "team"] as const;

export interface Profile {
  photoUri: string | null;
  name: string;
  position: (typeof positions)[number];
  district: string;
  experience: (typeof experiences)[number];
}

// Mock: the backend has no player profile yet, so nothing is saved.
export const profileApi = baseApi.injectEndpoints({
  endpoints: (build) => ({
    saveProfile: build.mutation<null, Profile>({
      queryFn: () => ({ data: null }),
    }),
  }),
});

export const { useSaveProfileMutation } = profileApi;
