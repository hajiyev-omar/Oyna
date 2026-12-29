import { File } from "expo-file-system";
import type { ImagePickerAsset } from "expo-image-picker";
import { toDataUrl } from "@/shared/lib/toDataUrl";
import type { AppDispatch } from "@/store/store";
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
  // null without a photo
  photoUpdatedAt: string | null;
  friendCount: number;
  // Friend requests that wait for an answer
  requestCount: number;
}

// The row of this player in the rating list of Baku.
interface MyRating {
  // null for a new player
  place: number | null;
  // Points in this month
  monthChange: number | null;
}

interface SaveApi {
  dispatch: AppDispatch;
  queryFulfilled: Promise<{ data: Profile }>;
}

// Shows the answer of the server at once. The profile is not loaded again: while the first one is being filled in,
// that would close the form.
async function showSaved(_: unknown, { dispatch, queryFulfilled }: SaveApi) {
  const { data } = await queryFulfilled.catch(() => ({ data: undefined }));
  if (data) dispatch(profileApi.util.updateQueryData("getProfile", data.id, () => data));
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
      onQueryStarted: showSaved,
      // The name and the position are in the matches too.
      invalidatesTags: ["Matches"],
    }),

    // The photo needs the token, so it is loaded here and not by the image itself.
    getMyPhoto: build.query<string, { userId: string; photoUpdatedAt: string }>({
      query: () => ({
        url: "/players/me/photo",
        responseHandler: async (response) =>
          response.ok ? toDataUrl(await response.blob()) : response.json(),
      }),
    }),

    getMyRating: build.query<MyRating | null, string>({
      query: () => ({ url: "/players/rating", params: { pageSize: 1 } }),
      transformResponse: ({ me }: { me: MyRating | null }) => me,
    }),

    uploadPhoto: build.mutation<Profile, ImagePickerAsset>({
      query: (photo) => {
        const body = new FormData();
        // The browser gives a ready file, the phone gives only its address.
        body.append("file", photo.file ?? new File(photo.uri));
        return { url: "/players/me/photo", method: "PUT", body };
      },
      onQueryStarted: showSaved,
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
  useGetMyPhotoQuery,
  useGetMyRatingQuery,
} = profileApi;
