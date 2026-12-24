import { Link } from "react-router";

export default function NotFoundPage() {
  return (
    <main className="flex min-h-screen w-full flex-col items-center justify-center gap-4">
      <h1 className="text-3xl font-semibold">404</h1>
      <Link to="/owner/login" className="underline">
        Oyna
      </Link>
    </main>
  );
}
