export type Role = "Player" | "Owner" | "Staff" | "CompanyHr" | "Admin";

export interface User {
  id: string;
  phone: string;
  roles: Role[];
}

export interface Session {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshTokenExpiresAt: string;
  serverTime: string;
  user: User;
  isNewUser: boolean;
}

export interface CodeSent {
  expiresInSeconds: number;
  resendInSeconds: number;
}

export interface ApiError {
  status: number | null;
  data?: { code?: string; attemptsLeft?: number; fields?: string[]; needed?: number; games?: number[]; missing?: string[] };
}

export type ApiResult =
  { data: unknown; error?: undefined } | { data?: undefined; error: ApiError };

export interface AuthState {
  status: "loading" | "error" | "ready";
  user: User | null;
  token: string | null;
}

// A section is null when the server could not count it.
export interface Dashboard {
  bookings: {
    today: number;
    todayChangePercent: number | null;
    monthTurnoverMinor: number;
    turnoverChangePercent: number | null;
    days: { date: string; count: number }[];
  } | null;
  fields: {
    active: number;
    activeChange: number;
    waitingApplications: number;
  } | null;
  companies: { waitingApplications: number } | null;
  disputes: { open: number } | null;
  forum: { openComplaints: number } | null;
  sms: { sent: number; confirmed: number } | null;
}

export type RequestStatus = "Submitted" | "Approved" | "Rejected";

export interface FieldRequestItem {
  id: string;
  number: number;
  status: RequestStatus;
  companyName: string;
  complexName: string;
  district: string;
  fieldCount: number;
  documentCount: number;
  submittedAt: string;
}

export interface FieldRequestList {
  items: FieldRequestItem[];
  total: number;
  averageReviewHours: number | null;
}

export interface FieldRequest {
  id: string;
  number: number;
  status: RequestStatus;
  submittedAt: string;
  form: {
    companyName: string;
    voen: string;
    directorName: string;
    address: string;
    district: string;
  };
  documents: FieldRequestFile[];
  photos: FieldRequestFile[];
}

export type DocumentKind = "Registration" | "DirectorId" | "Lease";

export interface FieldRequestFile {
  id: string;
  kind: DocumentKind | "Photo";
  name: string;
  sizeBytes: number;
}

export interface RequestReject {
  id: string;
  reason: string;
  message: string;
}

export type ComplexStatus = "Active" | "Hidden";

export interface Complex {
  id: string;
  name: string;
  companyName: string;
  fieldCount: number;
  status: ComplexStatus;
  // null for a hidden complex: until an admin shows it again
  hiddenUntil: string | null;
  hideReason: string | null;
}

export interface ComplexList {
  items: Complex[];
  total: number;
  fieldTotal: number;
}

export interface ComplexFilter {
  search?: string;
  status?: ComplexStatus;
}

export interface ComplexShow {
  id: string;
  reason: string;
}

export interface ComplexHide extends ComplexShow {
  days: number | null;
}

export interface CompanyRequestItem {
  id: string;
  number: number;
  status: RequestStatus;
  companyName: string;
  emailDomain: string;
  submittedAt: string;
  decidedAt: string | null;
}

export interface CompanyRequestList {
  items: CompanyRequestItem[];
}

export interface CompanyForm {
  companyName: string | null;
  voen: string | null;
  emailDomain: string | null;
  contactName: string | null;
  contactPhone: string | null;
  contactEmail: string | null;
}

export interface CompanyRequest {
  id: string;
  number: number;
  status: RequestStatus;
  // Empty values are possible while a rejected request is being corrected.
  form: CompanyForm;
  documents: { id: string; name: string }[];
  // The last decision. It stays when a rejected request is sent again.
  decision: { message: string | null } | null;
}

export type UserStatus = "Active" | "Warned" | "Blocked";

// null while the user has no player profile
export type UserPlayer = {
  name: string;
  // null until the player has 10 rated matches
  rating: number | null;
} | null;

export interface UserItem {
  id: string;
  number: number;
  phone: string;
  roles: Role[];
  status: UserStatus;
  // null for a blocked user: for good
  blockedUntil: string | null;
  player: UserPlayer;
}

export interface UserList {
  items: UserItem[];
  page: number;
  pageSize: number;
  total: number;
}

export interface UserFilter {
  search?: string;
  role?: Role;
  page: number;
}

export interface UserEvent {
  kind: "Played" | "NoShow" | "LateLeave" | "Complaint";
  at: string;
  matchId: string;
  complexName: string;
  ratingChange: number | null;
  // Only for a complaint. null means that it is still open.
  decision: "Rejected" | "NoResult" | null;
}

export interface UserMatch {
  id: string;
  startsAt: string;
  complexName: string;
  fieldName: string;
}

export interface UserCard {
  id: string;
  number: number;
  phone: string;
  roles: Role[];
  status: UserStatus;
  createdAt: string;
  // noShows is filled when the platform blocked the user by itself
  block: { reason: string | null; until: string | null; noShows: number | null } | null;
  warning: { reason: string } | null;
  loginLockedUntil: string | null;
  phoneHistory: { phone: string; since: string; until: string | null }[];
  serverTime: string;
  player: UserPlayer;
  upcomingMatches: UserMatch[];
  history: {
    matches: number;
    noShows: number;
    complaints: number;
    events: UserEvent[];
  };
}

export interface UserAction {
  id: string;
  action: "block" | "unblock" | "warn" | "clear-warning" | "phone" | "clear-login-lock";
  reason: string;
  // Only for "block". No days means for good.
  days?: number | null;
  matches?: "Remove" | "Keep";
  // Only for "phone"
  phone?: string;
}

// "Score": two different scores. "Person": "it was someone else" about a player.
export type DisputeKind = "Score" | "Person";
export type DisputeDecision = "ScoreA" | "ScoreB" | "Rejected" | "NoResult";
export type Side = "A" | "B";

export interface DisputeItem {
  id: string;
  number: number;
  kind: DisputeKind;
  match: { startsAt: string; complexName: string; format: string };
  openedBy: { name: string; side: Side | null; isCaptain: boolean };
  openedAt: string;
  // null while the dispute is open
  decision: DisputeDecision | null;
}

export interface DisputeList {
  items: DisputeItem[];
  pageSize: number;
  total: number;
  openCount: number;
}

export interface DisputeFilter {
  tab: "Open" | "Decided";
  page: number;
}

export interface Score {
  scoreA: number;
  scoreB: number;
}

export interface DisputeParty {
  player: { id: string; name: string } | null;
  score: Score | null;
  text: string | null;
  files: DisputeFile[];
}

export interface DisputeFile {
  id: string;
  contentType: string;
}

export interface DisputeEntry {
  player: { id: string; name: string };
  side: Side | null;
  enteredAt: string;
  method: "Qr" | "Manual";
  manualReason: "PhoneOff" | "NoPhone" | "CodeNotRead" | "Other" | null;
  staffName: string;
}

export interface AnswerCounts {
  scoreA: number;
  scoreB: number;
  samePerson: number;
  otherPerson: number;
  dontKnow: number;
  notAnswered: number;
}

export interface Dispute extends Omit<DisputeItem, "decision"> {
  // Side A and side B, or who complains and about whom
  first: DisputeParty;
  second: DisputeParty;
  entries: DisputeEntry[];
  enteredCount: number;
  seatCount: number;
  // null until the players are asked
  question: { counts: AnswerCounts } | null;
  decision: { decision: DisputeDecision; reason: string; at: string } | null;
}

export interface DisputeDecide {
  id: string;
  decision: DisputeDecision;
  reason: string;
}

export type ForumTab = "Open" | "Hidden";
export type ForumReason = "Insult" | "Advertising" | "FalseReview" | "Other";

// One message with all its complaints
export interface ForumReportItem {
  messageId: string;
  title: string;
  // The most common reason
  reason: ForumReason;
  complaints: number;
}

export interface ForumReportList {
  items: ForumReportItem[];
  openComplaints: number;
}

// null when the account is deleted
export type ForumAuthor = { id: string; name: string; rating: number | null } | null;

export interface ForumMessage {
  id: string;
  author: ForumAuthor;
  // Written by the platform, not by a player
  isOfficial: boolean;
  text: string;
  isHidden: boolean;
  createdAt: string;
}

export interface ForumReport {
  message: ForumMessage;
  // "first" is the first message of the topic
  topic: { title: string; first: ForumMessage };
  // Only of the open complaints
  reasons: { reason: ForumReason; count: number }[];
  complaints: {
    player: ForumAuthor;
    reason: ForumReason;
    comment: string | null;
    at: string;
    // null while the complaint is open
    decision: "Rejected" | "Hidden" | null;
  }[];
  authorPast: { hiddenMessages: number; writingBannedUntil: string | null };
}

export interface ForumDecide {
  id: string;
  decision: "Reject" | "Hide" | "HideAndBan";
}

export interface ForumUndo {
  id: string;
  reason: string;
}

export interface SettingsValues {
  freeCancellationHours: number;
  activeMatchLimit: number;
  holdMinutes: number;
  minLeadMinutes: number;
  entryOpensMinutes: number;
  secondCaptainHours: number;
  noResultHours: number;
  autoBlockNoShows: number;
}

export type SettingName = keyof SettingsValues;

export interface SettingsSave extends SettingsValues {
  version: number;
}

export type Settings = SettingsSave;

export interface SettingsHistory {
  items: {
    version: number;
    changedAt: string;
    // The id of the admin
    changedBy: string;
    changes: { setting: SettingName; oldValue: number; newValue: number }[];
  }[];
  pageSize: number;
  total: number;
}

export type ChampionshipStatus =
  | "Draft"
  | "Registration"
  | "Closed"
  | "Running"
  | "Finished"
  | "Cancelled";
export type ChampionshipFormat = "5x5" | "6x6" | "7x7";
export type ChampionshipSystem = "GroupsPlayOff" | "PlayOff" | "League";

// null in this form means "not filled in yet". Money is in qepik.
export interface ChampionshipForm {
  name: { az: string | null; ru: string | null; en: string | null };
  format: ChampionshipFormat | null;
  system: ChampionshipSystem | null;
  places: number | null;
  // Dates look like "2026-12-28"
  startsOn: string | null;
  endsOn: string | null;
  registrationUntil: string | null;
  squadSize: number | null;
  complexIds: string[];
  corporateOnly: boolean;
  minTeamRating: number | null;
  entryFeeMinor: number | null;
  prizesMinor: { first: number | null; second: number | null; third: number | null };
}

export interface ChampionshipItem
  extends Pick<
    ChampionshipForm,
    "name" | "format" | "system" | "corporateOnly" | "startsOn" | "endsOn" | "places" | "entryFeeMinor"
  > {
  id: string;
  status: ChampionshipStatus;
  // Approved teams
  teams: number;
}

export interface ChampionshipList {
  items: ChampionshipItem[];
  total: number;
}

export interface Championship {
  id: string;
  status: ChampionshipStatus;
  version: number;
  form: ChampionshipForm;
  // Approved teams
  teams: number;
  // Applications without a decision
  waiting: number;
  cancelReason: string | null;
  // null until the groups are formed
  draw: {
    groups: {
      name: string | null;
      teams: { id: string; name: string; rating: number | null }[];
    }[];
  } | null;
}

export interface ChampionshipCreate extends ChampionshipForm {
  // The same id for a repeated request, so there are never two drafts
  requestId: string;
}

export interface ChampionshipSave extends ChampionshipForm {
  id: string;
  version: number;
}

export interface ChampionshipPublish {
  id: string;
  version: number;
}

export interface BusyComplex {
  id: string;
  name: string;
  isHidden: boolean;
  // false: the complex has no field of this format
  hasField: boolean;
  periods: { date: string; from: string; to: string }[];
}

export interface BusyComplexes {
  complexes: BusyComplex[];
}

export type ApplicationStatus = "Waiting" | "Approved" | "Rejected" | "Withdrawn";

export interface Application {
  id: string;
  team: { id: string; name: string };
  // null for a new team
  rating: number | null;
  captain: { id: string; name: string };
  status: ApplicationStatus;
  appliedAt: string;
  rejectReason: string | null;
  // Players who cannot play for the team any more
  squadProblems: { playerId: string; name: string; problem: "LeftTeam" | "Blocked" }[];
}

export interface ApplicationDetails extends Application {
  squad: {
    id: string;
    name: string;
    position: "Goalkeeper" | "Defender" | "Midfielder" | "Forward";
    rating: number | null;
  }[];
}

export interface ApplicationList {
  items: Application[];
  pageSize: number;
  total: number;
}

export interface ApplicationIds {
  championshipId: string;
  applicationId: string;
}

export interface ApplicationReject extends ApplicationIds {
  reason: string;
}

export interface ChampionshipReopen {
  id: string;
  registrationUntil: string;
}

export interface ChampionshipCancel {
  id: string;
  reason: string;
}

export interface FieldsFilter {
  complexId: string;
  format: ChampionshipFormat;
}

export interface FieldList {
  items: { id: string; name: string }[];
}

export interface FieldHours {
  hours: { startsAt: string; time: string; status: "Free" | "Taken" }[];
}

export type GameStage =
  | "Group"
  | "RoundOf32"
  | "RoundOf16"
  | "QuarterFinal"
  | "SemiFinal"
  | "ThirdPlace"
  | "Final";

type GameTeam = { id: string; name: string } | null;

export interface GameSlot {
  fieldName: string;
  complexName: string;
  startsAt: string;
}

export interface GameResult {
  // "Technical" is 3:0 because one team did not play
  kind: "Played" | "Technical";
  scoreA: number;
  scoreB: number;
  penaltiesA: number | null;
  penaltiesB: number | null;
  winnerTeamId: string | null;
  goals: { playerId: string; count: number }[];
}

export interface Game {
  id: string;
  number: number;
  stage: GameStage;
  group: string | null;
  round: number | null;
  // null until the games before it are over
  teamA: GameTeam;
  teamB: GameTeam;
  // Where the team comes from: "A1" is the first of group A, "W13" the winner of game 13
  fromA: string | null;
  fromB: string | null;
  applicationA: string | null;
  applicationB: string | null;
  slot: GameSlot | null;
  // The server is still booking this time
  pendingSlot: GameSlot | null;
  // Why the last change of the time did not happen
  slotProblem: string | null;
  isLive: boolean;
  result: GameResult | null;
  // Changes with every result, so two admins cannot overwrite each other
  resultNo: number;
}

export interface StandingsRow {
  place: number;
  team: { id: string; name: string };
  played: number;
  wins: number;
  draws: number;
  losses: number;
  goalsFor: number;
  goalsAgainst: number;
  points: number;
}

export interface StandingsGroup {
  name: string;
  rows: StandingsRow[];
}

export interface GameIds {
  championshipId: string;
  gameId: string;
}

export interface GamePlan extends GameIds {
  fieldId: string;
  startsAt: string;
}

export interface GameResultSave extends GameIds {
  resultNo: number;
  kind: GameResult["kind"];
  scoreA: number | null;
  scoreB: number | null;
  penaltiesA: number | null;
  penaltiesB: number | null;
  goals: { playerId: string; count: number }[];
  loserTeamId: string | null;
}

export interface GameResultRemove extends GameIds {
  resultNo: number;
}

export interface PartnerField {
  name: string;
  format: "5x5" | "6x6" | "7x7" | "8x8" | "11x11";
  surface: "ArtificialGrass" | "NaturalGrass" | "Parquet" | "Rubber";
  indoor: boolean;
  lengthMeters: number | null;
  widthMeters: number | null;
  // null only while the owner types
  pricePerHourMinor: number | null;
}

export interface PartnerForm {
  companyName: string | null;
  voen: string | null;
  directorName: string | null;
  complexName: string | null;
  address: string | null;
  district: string | null;
  latitude: number | null;
  longitude: number | null;
  amenities: string[] | null;
  opensAt: string | null;
  closesAt: string | null;
  fields: PartnerField[] | null;
}

export interface Decision {
  reason: string | null;
  message: string | null;
}

export interface PartnerApplication {
  id: string;
  number: number;
  status: "Draft" | RequestStatus;
  form: PartnerForm;
  documents: FieldRequestFile[];
  photos: FieldRequestFile[];
  savedAt: string;
  submittedAt: string | null;
  // The last one. It stays while a rejected application is corrected.
  decision: Decision | null;
}

export interface OwnerComplex {
  id: string;
  name: string;
}

export type StaffRole = "Scanner" | "Manager";

export interface NewStaffMember {
  complexId: string;
  phone: string;
  name: string;
  role: StaffRole;
}

export interface StaffMember extends NewStaffMember {
  id: string;
  complexName: string;
  scansThisMonth: number;
  // null until the first use of the scanner
  lastActiveAt: string | null;
}

export interface CompanyApplication {
  id: string;
  number: number;
  status: "Draft" | RequestStatus;
  form: CompanyForm;
  documents: { id: string; name: string; sizeBytes: number }[];
  submittedAt: string | null;
  // The last one. It stays while a rejected application is corrected.
  decision: Decision | null;
}
