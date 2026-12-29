import { router } from "expo-router";

export const openTeam = (team: { id: string }) =>
  router.push({ pathname: "/teams/[id]", params: { id: team.id } });
