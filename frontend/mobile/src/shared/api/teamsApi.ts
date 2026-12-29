import { File } from "expo-file-system";
import type { ImagePickerAsset } from "expo-image-picker";
import { toDataUrl } from "@/shared/lib/toDataUrl";
import { baseApi } from "./baseApi";
import type { Friend } from "./friendsApi";

export const teamFormats = ["5x5", "6x6", "7x7"] as const;
export const joinPolicies = ["ByInvitation", "ByRequest", "Everyone"] as const;

export type TeamRole = "Captain" | "Deputy" | "Player";
export type TeamMembership = "None" | "RequestSent" | "Invited" | "Member";

export interface TeamForm {
  name: string;
  district: string;
  format: (typeof teamFormats)[number];
  joinPolicy: (typeof joinPolicies)[number];
}

interface TeamSummary {
  name: string;
  // null without a logo
  logoUpdatedAt: string | null;
  // null until the team has 5 rated matches
  rating: number | null;
  memberCount: number;
}

export interface MyTeam extends TeamSummary, Omit<TeamForm, "joinPolicy"> {
  id: string;
  // The place among all teams of Baku, null for a new team
  place: number | null;
  // Rated matches
  matches: number;
  role: TeamRole;
}

export interface TeamInvitation extends TeamSummary {
  teamId: string;
}

export interface TeamMember extends Pick<Friend, "id" | "name" | "position" | "rating"> {
  role: TeamRole;
}

export interface Team extends TeamSummary, TeamForm {
  id: string;
  place: number | null;
  // Rated matches only
  record: {
    matches: number;
    wins: number;
    draws: number;
    losses: number;
    // At most 5, newest first
    last: ("Win" | "Draw" | "Loss")[];
  };
  maxMembers: number;
  // The captain, then deputies, then players
  members: TeamMember[];
  me: {
    membership: TeamMembership;
    // null when not in the team
    role: TeamRole | null;
    // Open requests, null for an ordinary player
    requestCount: number | null;
  };
}

interface TeamRequests {
  items: Omit<TeamMember, "role">[];
  total: number;
}

export const teamsApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => ({
    // The user id is only for the cache: another user must not see these teams.
    getMyTeams: build.query<{ invitations: TeamInvitation[]; teams: MyTeam[] }, string>({
      query: () => "/teams/mine",
      providesTags: ["Teams"],
    }),

    getTeam: build.query<Team, { id: string; userId: string }>({
      query: ({ id }) => `/teams/${id}`,
      providesTags: ["Teams"],
    }),

    // The logo needs the token, so it is loaded here and not by the image itself. A new logo has a new date.
    getTeamLogo: build.query<string, { teamId: string; logoUpdatedAt: string }>({
      query: ({ teamId }) => ({
        url: `/teams/${teamId}/logo`,
        responseHandler: async (response) =>
          response.ok ? toDataUrl(await response.blob()) : response.json(),
      }),
      keepUnusedDataFor: 600,
    }),

    // A repeat with the same request id and data gives the same team.
    createTeam: build.mutation<Team, TeamForm & { requestId: string }>({
      query: (body) => ({ url: "/teams", method: "POST", body }),
      invalidatesTags: ["Teams"],
    }),

    updateTeam: build.mutation<Team, TeamForm & { id: string }>({
      query: ({ id, ...body }) => ({ url: `/teams/${id}`, method: "PUT", body }),
      invalidatesTags: ["Teams"],
    }),

    uploadTeamLogo: build.mutation<Team, { teamId: string; logo: ImagePickerAsset }>({
      query: ({ teamId, logo }) => {
        const body = new FormData();
        // The browser gives a ready file, the phone gives only its address.
        body.append("file", logo.file ?? new File(logo.uri));
        return { url: `/teams/${teamId}/logo`, method: "PUT", body };
      },
      invalidatesTags: ["Teams"],
    }),

    // Joins at once or sends a request: the rule is in the team.
    joinTeam: build.mutation<{ membership: TeamMembership }, string>({
      query: (teamId) => ({ url: `/teams/${teamId}/join`, method: "POST" }),
      invalidatesTags: ["Teams"],
    }),

    leaveTeam: build.mutation<null, string>({
      query: (teamId) => ({ url: `/teams/${teamId}/leave`, method: "POST" }),
      invalidatesTags: ["Teams"],
    }),

    answerTeamInvitation: build.mutation<null, { teamId: string; answer: "accept" | "decline" }>({
      query: ({ teamId, answer }) => ({
        url: `/teams/${teamId}/invitation/${answer}`,
        method: "POST",
      }),
      invalidatesTags: ["Teams"],
    }),

    // Oldest first. For the captain and the deputies.
    getTeamRequests: build.query<TeamRequests, string>({
      query: (teamId) => ({ url: `/teams/${teamId}/requests`, params: { pageSize: 100 } }),
      providesTags: ["Teams"],
    }),

    answerTeamRequest: build.mutation<
      null,
      { teamId: string; playerId: string; answer: "accept" | "decline" }
    >({
      query: ({ teamId, playerId, answer }) => ({
        url: `/teams/${teamId}/requests/${playerId}/${answer}`,
        method: "POST",
      }),
      invalidatesTags: ["Teams"],
    }),

    // A player who has already asked is in the team at once.
    inviteToTeam: build.mutation<
      { membership: TeamMembership },
      { teamId: string; playerId: string }
    >({
      query: ({ teamId, playerId }) => ({
        url: `/teams/${teamId}/invitations/${playerId}`,
        method: "POST",
      }),
      invalidatesTags: ["Teams"],
    }),

    removeTeamMember: build.mutation<null, { teamId: string; playerId: string }>({
      query: ({ teamId, playerId }) => ({
        url: `/teams/${teamId}/members/${playerId}`,
        method: "DELETE",
      }),
      invalidatesTags: ["Teams"],
    }),

    setTeamRole: build.mutation<
      null,
      { teamId: string; playerId: string; role: "Deputy" | "Player" }
    >({
      query: ({ teamId, playerId, role }) => ({
        url: `/teams/${teamId}/members/${playerId}/role`,
        method: "PUT",
        body: { role },
      }),
      invalidatesTags: ["Teams"],
    }),

    // The old captain becomes an ordinary player.
    handOverTeam: build.mutation<null, { teamId: string; playerId: string }>({
      query: ({ teamId, playerId }) => ({
        url: `/teams/${teamId}/captain`,
        method: "PUT",
        body: { playerId },
      }),
      invalidatesTags: ["Teams"],
    }),
  }),
});

export const {
  useGetMyTeamsQuery,
  useGetTeamQuery,
  useGetTeamLogoQuery,
  useCreateTeamMutation,
  useUpdateTeamMutation,
  useUploadTeamLogoMutation,
  useJoinTeamMutation,
  useLeaveTeamMutation,
  useAnswerTeamInvitationMutation,
  useGetTeamRequestsQuery,
  useAnswerTeamRequestMutation,
  useInviteToTeamMutation,
  useRemoveTeamMemberMutation,
  useSetTeamRoleMutation,
  useHandOverTeamMutation,
} = teamsApi;
