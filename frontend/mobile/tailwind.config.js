/** @type {import('tailwindcss').Config} */
module.exports = {
  content: ["./src/**/*.{ts,tsx}"],
  darkMode: "class",
  presets: [require("nativewind/preset")],
  theme: {
    extend: {
      colors: {
        background: "#f3f5ef",
        surface: "#fcfdfb",
        ink: "#0f2a1f",
        "text-secondary": "#4d5b54",
        brand: "#187a41",
        "brand-pressed": "#12613a",
        "brand-soft": "#e3f1e8",
        lime: "#b8e94a",
        "surface-muted": "#e9ede6",
        border: "#d9ded6",
        "input-strong": "#8a948c",
        "warning-soft": "#fbefcb",
        "warning-text": "#3a2a05",
        danger: "#8e3329",
        "danger-soft": "#f6e3df",
        // The dark screens of the staff scanner
        night: "#0a1c14",
        "night-surface": "#1c3a2d",
        "night-border": "#2b4a3c",
        "on-night": "#c9d6cf",
      },
      // React Native needs a separate font file for every weight.
      fontFamily: {
        heading: ["Oswald_600SemiBold"],
        body: ["Inter_400Regular"],
        "body-bold": ["Inter_600SemiBold"],
      },
    },
  },
};
