import { Link } from "react-router";

export default function NotFoundPage() {
  return (
    <main className="flex min-h-dvh w-full flex-col items-center justify-center gap-4">
      <h1 className="font-heading text-3xl font-semibold">404</h1>
      <Link to="/" className="font-semibold text-brand">
        Oyna
      </Link>
    </main>
  );
}
