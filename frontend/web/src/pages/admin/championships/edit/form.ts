import type {
  ChampionshipForm,
  ChampionshipStatus,
  ChampionshipSystem,
} from "@/shared/api/types";

export const emptyForm: ChampionshipForm = {
  name: { az: null, ru: null, en: null },
  format: null,
  system: null,
  places: null,
  startsOn: null,
  endsOn: null,
  registrationUntil: null,
  squadSize: null,
  complexIds: [],
  corporateOnly: false,
  minTeamRating: null,
  entryFeeMinor: null,
  prizesMinor: { first: null, second: null, third: null },
};

export const formats = ["5x5", "6x6", "7x7"] as const;
export const systems = ["GroupsPlayOff", "PlayOff", "League"] as const;

// How many teams each system can have
export const placesOf: Record<ChampionshipSystem, number[]> = {
  GroupsPlayOff: [8, 16, 32],
  PlayOff: [4, 8, 16, 32],
  League: [3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20],
};

export const suggestedSquad = { "5x5": 8, "6x6": 9, "7x7": 10 };

type FieldName = keyof ChampionshipForm;

// What can still be changed after publishing. The rest stays, because teams applied for it.
const editable: Record<Exclude<ChampionshipStatus, "Draft">, FieldName[]> = {
  Registration: ["name", "complexIds", "startsOn", "endsOn", "registrationUntil"],
  Closed: ["name", "complexIds", "startsOn", "endsOn"],
  Running: ["name", "complexIds", "endsOn"],
  Finished: [],
  Cancelled: [],
};

export function isFieldLocked(status: ChampionshipStatus, field: FieldName) {
  return status !== "Draft" && !editable[status].includes(field);
}

// Every group of inputs gets these props.
export interface FormProps {
  form: ChampionshipForm;
  change: (values: Partial<ChampionshipForm>) => void;
  isLocked: (field: FieldName) => boolean;
}
