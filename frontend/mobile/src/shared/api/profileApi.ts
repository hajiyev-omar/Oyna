import { File } from "expo-file-system";
import type { ImagePickerAsset } from "expo-image-picker";
import { baseApi } from "./baseApi";

export const positions = ["Goalkeeper", "Defender", "Midfielder", "Forward"] as const;
export const experiences = ["Rare", "Regular", "Club"] as const;

export interface ProfileForm {
  name: string;
  position: (typeof positions)[number];
  district: string;
}

export interface NewProfile extends ProfileForm {
  experience: (typeof experiences)[number];
}

export interface Profile extends ProfileForm {
  id: string;
  // null until the player has 10 rated matches
  rating: number | null;
}

export const profileApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see an old profile.
    getProfile: build.query<Profile, string>({
      query: () => "/players/me",
      providesTags: ["Profile"],
    }),

    createProfile: build.mutation<Profile, NewProfile>({
      query: (body) => ({ url: "/players/me", method: "POST", body }),
    }),

    updateProfile: build.mutation<Profile, ProfileForm>({
      query: (body) => ({ url: "/players/me", method: "PUT", body }),
    }),

    uploadPhoto: build.mutation<Profile, ImagePickerAsset>({
      query: (photo) => {
        const body = new FormData();
        // The browser gives a ready file, the phone gives only its address.
        body.append("file", photo.file ?? new File(photo.uri));
        return { url: "/players/me/photo", method: "PUT", body };
      },
      // Without a photo the ticket has no code.
      invalidatesTags: ["Ticket"],
    }),
  }),
});

export const {
  useGetProfileQuery,
  useCreateProfileMutation,
  useUpdateProfileMutation,
  useUploadPhotoMutation,
} = profileApi;
