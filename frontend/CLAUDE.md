# Oyna — frontend

Football field booking and player matching in Baku. Diploma MVP.

## Stack
- mobile/: React Native (Expo), TypeScript, NativeWind
- web/: React + Vite, TypeScript, Tailwind (owner, admin and company cabinets)
- UI language: Azerbaijani by default, Russian and English switchable. No hard-coded strings: use i18n from day one.
- Backend: separate .NET API (/api/v1). The OpenAPI contract is not written yet: keep all data access in one api/ layer and use mocks there. Do not invent final endpoint shapes.

## Design
- design/SCREENS.md: list of screens. design/png/: how each looks. design/html/: exact sizes, colors, texts and navigation links.
- The .dc.html files are design references, not code to copy. Build real components; ignore the DCLogic script at the bottom.
- M- = player app, S- = staff scanner, O- = owner web, A- = admin web, H- = company (HR) web, Main = design system.
- Names, numbers and dates on screens are sample data.

## Tokens (from design/png/Main.png)
ink #0F2A1F, text-secondary #4D5B54, accent #187A41, accent-pressed #12613A, accent-soft #E3F1E8,
lime #B8E94A (dark background only), bg #F3F5EF, surface #FCFDFB, surface-muted #E9EDE6,
border #D9DED6 (inputs #8A948C), warning #F2C14E (text #3A2A05), danger #B5473A (bg #F6E3DF)
Fonts: Oswald 600 for titles, Inter for the rest. 4px grid. Radius 8/12/16/24/full.
Button height 52, touch area at least 44. Mobile frame 390x844, web 1440.

## Product rules
- No online payment in the MVP. Price is information only, paid at the field.
- A booking is confirmed when the captain creates the match. A 10 min slot hold exists only while filling the form.
- A match can be created no later than 60 min before start.
- A player has at most 2 active matches. Leaving more than 24h before start has no penalty.
- QR entry opens 30 min before the match; only field staff scan it.
- Login: SMS code to a +994 number, no password. Admin signs in through Keycloak.
- No SIMA verification in the MVP.

## How to work
- Plan first, then code. One screen or component per step, and compare it with the PNG.
- Ask when a rule or a screen is unclear instead of guessing.

## Scope
This folder is the frontend. Backend rules in ../CLAUDE.md do not apply here. Never edit files outside frontend/.
