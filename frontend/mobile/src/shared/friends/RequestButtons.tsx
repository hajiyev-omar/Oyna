import { useAnswerFriendMutation } from "@/shared/api/friendsApi";
import { AnswerButtons } from "@/shared/ui/AnswerButtons";

// For a player who asks to be friends.
export function RequestButtons({ player }: { player: { id: string; name: string } }) {
  const [answerFriend, { isLoading, isSuccess, error }] = useAnswerFriendMutation();

  return (
    <AnswerButtons
      name={player.name}
      // After success the buttons go away together with the new list.
      disabled={isLoading || isSuccess}
      error={error}
      onAnswer={(answer) => answerFriend({ id: player.id, answer })}
    />
  );
}
