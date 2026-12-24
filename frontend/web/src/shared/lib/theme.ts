const root = document.documentElement;

root.classList.toggle("dark", localStorage.getItem("theme") === "dark");

export function isDarkTheme() {
  return root.classList.contains("dark");
}

export function setDarkTheme(dark: boolean) {
  root.classList.toggle("dark", dark);
  localStorage.setItem("theme", dark ? "dark" : "light");
}
