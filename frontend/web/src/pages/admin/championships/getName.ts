import type { ChampionshipForm } from "@/shared/api/types";

// A draft can have no name in the chosen language yet, then any other one is shown.
export function getName(name: ChampionshipForm["name"], language: string) {
  return (
    name[language as keyof typeof name] ?? name.az ?? name.ru ?? name.en
  );
}
