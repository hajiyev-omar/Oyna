# Oyna — frontend

Football field booking and player matching in Baku. Diploma MVP.

## Scope
- This folder is the frontend. Backend rules in ../CLAUDE.md do not apply here.
- Never edit files outside frontend/.

## Current task
Player screens of the mobile app: branch `frontend-mobile`, only `mobile/`.
One screen at a time, one commit per screen.
1. Fields: M-11, M-13, M-12, M-14 (fields.yaml)
2. Holding a slot and creating a match: M-15 to M-19 (matches.yaml)
3. Open games, joining, my games: M-20 to M-24, M-28 (matches.yaml)
4. Ticket: M-25. Staff scanner: S-00 to S-04 (access.yaml)
5. Score and disputes: M-26 (results.yaml)
6. Profile, friends, rating: M-09, M-10, M-35, M-36 (players.yaml)
7. Teams M-29 to M-32, championships M-42 to M-45, forum M-38 to M-41

A tab or a button appears together with its screen, never before it.
Not now, there is no API: the rating and reviews of a field, notifications,
team challenges (M-33, M-34).

## Stack
- mobile/: React Native (Expo), TypeScript, NativeWind
- web/: React + Vite, TypeScript, Tailwind
- UI language: Azerbaijani by default, Russian and English switchable.
  All texts go through i18n.

## Auth
- Our own auth, no Keycloak. All roles (Player, Owner, Staff, Admin) sign in
  with a +994 number and a 6-digit SMS code. No password.
- A-01 shows Keycloak in the design: build it with the O-01 form instead,
  keeping the admin title.
- Access token 15 min, kept in memory. Refresh token 30 days:
  web gets it as an HttpOnly cookie (use credentials: 'include'),
  mobile keeps it in expo-secure-store. Never use localStorage for tokens.
- On 401: refresh once, retry, otherwise go to login. Only one refresh
  may run at a time, because the refresh token rotates.
- Contract: ../docs/api/auth.yaml is the source of truth. No auth mocks: run the
  backend on http://localhost:5010. In Development the test
  numbers +99450000xxxx always get the code 123456.

## Data
All requests go through the api/ layer; web uses RTK Query
(shared/api/baseApi.ts, endpoints via injectEndpoints). Users in the admin (A-07, A-08):
../docs/api/admin-users.yaml. Field applications and complexes
(A-03 to A-05, O-02, O-03) and fields for players: ../docs/api/fields.yaml. Company applications (A-06, H-01, H-02):
../docs/api/companies.yaml. Player profile, rating list and friends (M-05, M-09, M-10, M-35, M-36):
../docs/api/players.yaml. Teams, rosters and the team rating (M-29 to M-32, team tab of M-35):
../docs/api/teams.yaml. Holding a slot and matches (M-15 to M-24, M-28 to M-28d):
../docs/api/matches.yaml. The score, the rating after a match and disputes (M-26 to M-26d, A-09, A-10): ../docs/api/results.yaml. Staff, tickets and the scanner (O-11, M-25, M-25b, S-00 to S-04b): ../docs/api/access.yaml.
The dashboard and the menu badges (A-02): ../docs/api/dashboard.yaml.
Championships and their games (A-11 to A-13, M-42 to M-45): ../docs/api/championships.yaml.
Forum and its complaints (A-14, M-38 to M-41): ../docs/api/community.yaml.
Calendar, own bookings, cancelling, closing time and prices (O-04 to O-06, O-10): ../docs/api/owner.yaml.
Other endpoints have no contract yet: use mocks and do not invent final shapes.

## Design
- design/SCREENS.md: list of screens. design/png/: how each looks.
  design/html/: exact sizes, colors, texts, icons and navigation.
- .dc.html files are references, not code to copy. Ignore the DCLogic script.
- M- player app, S- staff scanner, O- owner web, A- admin web,
  H- company web, Main = design system.
- Names, numbers and dates on screens are sample data.

## Tokens
ink #0F2A1F, text-secondary #4D5B54, accent #187A41, accent-pressed #12613A,
accent-soft #E3F1E8, lime #B8E94A (dark background only), bg #F3F5EF,
surface #FCFDFB, surface-muted #E9EDE6, border #D9DED6 (inputs #8A948C),
warning #F2C14E (text #3A2A05), danger #B5473A (bg #F6E3DF)
Fonts: Oswald 600 for titles, Inter for the rest. 4px grid.
Radius 8/12/16/24/full. Button height 52, touch area at least 44.
Mobile frame 390x844, web 1440.

## Product rules
- No online payment. Price is information only, paid at the field.
- No SIMA verification.

## How to work
- Port screens 1:1. Build shared components first and reuse them.
- After each screen take a Playwright screenshot (web 1440, Expo web 390x844),
  compare with the PNG and fix differences.
- One commit per group. No teaching, do not ask the developer to write code.
- Ask only when something in the design is contradictory or unclear.
