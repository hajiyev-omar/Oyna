import type { Dashboard } from "../dashboardApi";

export const dashboardMock: Dashboard = {
  bookingsToday: 312,
  bookingsBefore: 286,

  turnover: 14820000,
  turnoverBefore: 13230000,

  activeFields: 86,
  activeFieldsBefore: 82,

  bookingsPerDay: [209, 245, 229, 260, 298, 339, 286, 220, 249, 238, 271, 305, 352, 312],

  fieldRequests: 3,
  companyRequests: 1,
  disputes: 2,
  forumReports: 5,

  smsSent: 1284,
  smsConfirmed: 1097,
  smsCost: 6400,
  smsBudget: 15000,
};
