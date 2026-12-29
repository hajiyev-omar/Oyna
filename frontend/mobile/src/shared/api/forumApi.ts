import { baseApi } from "./baseApi";

export const sections = ["Reviews", "Search", "Tactics", "About"] as const;
export const reasons = ["Insult", "Advertising", "FalseReview", "Other"] as const;

export type Section = (typeof sections)[number];
export type Reason = (typeof reasons)[number];

export interface Author {
  id: string;
  name: string;
  // null for a new player
  rating: number | null;
}

export interface TopicCard {
  id: string;
  section: Section;
  title: string;
  // null for an official topic and a deleted account
  author: Author | null;
  isOfficial: boolean;
  isPinned: boolean;
  createdAt: string;
  replies: number;
  likes: number;
}

// Of a hidden one only the id and the date mean something.
export interface Message {
  id: string;
  author: Author | null;
  isOfficial: boolean;
  isTopicAuthor: boolean;
  text: string | null;
  isHidden: boolean;
  quote: {
    messageId: string;
    author: string | null;
    text: string | null;
    isHidden: boolean;
  } | null;
  likes: number;
  isLiked: boolean;
  isMine: boolean;
  hasComplained: boolean;
  createdAt: string;
}

export interface Topic {
  id: string;
  section: Section;
  // null when the topic is hidden
  title: string | null;
  isHidden: boolean;
  replyCount: number;
  // On every page
  first: Message;
  // Oldest first
  replies: Message[];
  nextCursor: string | null;
  // The writing ban of the caller
  writingBannedUntil: string | null;
}

interface Forum {
  sections: { section: Section; topics: number }[];
  popular: TopicCard[];
  writingBannedUntil: string | null;
}

interface TopicPage {
  total: number;
  items: TopicCard[];
  nextCursor: string | null;
}

export interface ReviewComplex {
  id: string;
  name: string;
  // Only a player who has played there
  canReview: boolean;
}

interface NewTopic {
  requestId: string;
  section: Section;
  // Only for a review
  complexId: string | null;
  title: string;
  text: string;
}

// The user id is only for the cache: likes and bans of another user must not be shown.
interface TopicArg {
  id: string;
  userId: string;
}

interface MessageArg {
  topic: TopicArg;
  messageId: string;
}

// There are no tags: every screen of the forum loads its data again when it is opened.
export const forumApi = baseApi.injectEndpoints({
  // Without this every hot reload shows a red error.
  overrideExisting: __DEV__,
  endpoints: (build) => {
    const changeMessage = ({ topic, messageId }: MessageArg, change: (message: Message) => void) =>
      forumApi.util.updateQueryData("getTopic", topic, ({ pages }) => {
        for (const message of pages.flatMap((page) => [page.first, ...page.replies])) {
          if (message.id === messageId) change(message);
        }
      });

    return {
      getForum: build.query<Forum, string>({ query: () => "/forum" }),

      getTopics: build.infiniteQuery<
        TopicPage,
        { section: Section; sort: "New" | "Popular" },
        string | undefined
      >({
        query: ({ queryArg, pageParam }) => ({
          url: "/forum/topics",
          params: { ...queryArg, cursor: pageParam },
        }),
        infiniteQueryOptions: {
          initialPageParam: undefined,
          getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
        },
      }),

      getTopic: build.infiniteQuery<Topic, TopicArg, string | undefined>({
        query: ({ queryArg, pageParam }) => ({
          url: `/forum/topics/${queryArg.id}`,
          params: { cursor: pageParam },
        }),
        infiniteQueryOptions: {
          initialPageParam: undefined,
          getNextPageParam: ({ nextCursor }) => nextCursor ?? undefined,
        },
      }),

      getReviewComplexes: build.query<{ items: ReviewComplex[] }, string>({
        query: () => "/forum/complexes",
      }),

      // A repeat with the same request id and data gives the same topic or reply.
      createTopic: build.mutation<Topic, NewTopic>({
        query: (body) => ({ url: "/forum/topics", method: "POST", body }),
      }),

      sendReply: build.mutation<
        Message,
        { topicId: string; requestId: string; text: string; quotedId: string | null }
      >({
        query: ({ topicId, ...body }) => ({
          url: `/forum/topics/${topicId}/replies`,
          method: "POST",
          body,
        }),
      }),

      // The heart changes at once and goes back after an error.
      setLike: build.mutation<null, MessageArg & { isLiked: boolean }>({
        query: ({ messageId, isLiked }) => ({
          url: `/forum/messages/${messageId}/like`,
          method: isLiked ? "PUT" : "DELETE",
        }),
        async onQueryStarted({ isLiked, ...arg }, { dispatch, queryFulfilled }) {
          const patch = dispatch(
            changeMessage(arg, (message) => {
              message.isLiked = isLiked;
              message.likes += isLiked ? 1 : -1;
            }),
          );
          queryFulfilled.catch(patch.undo);
        },
      }),

      complain: build.mutation<null, MessageArg & { reason: Reason; comment: string | null }>({
        query: ({ messageId, reason, comment }) => ({
          url: `/forum/messages/${messageId}/complaints`,
          method: "POST",
          body: { reason, comment },
        }),
        async onQueryStarted(arg, { dispatch, queryFulfilled }) {
          try {
            await queryFulfilled;
            dispatch(
              changeMessage(arg, (message) => {
                message.hasComplained = true;
              }),
            );
          } catch {
            // The form shows the error.
          }
        },
      }),
    };
  },
});

export const {
  useGetForumQuery,
  useGetTopicsInfiniteQuery,
  useGetTopicInfiniteQuery,
  useGetReviewComplexesQuery,
  useCreateTopicMutation,
  useSendReplyMutation,
  useSetLikeMutation,
  useComplainMutation,
} = forumApi;
