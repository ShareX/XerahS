"use client";

import Link from "next/link";

export default function ErrorPage({
  error,
  reset,
}: Readonly<{
  error: Error & { digest?: string };
  reset: () => void;
}>) {
  return (
    <section className="card sign-wall">
      <p className="eyebrow">XerahS Cloud</p>
      <h2>Something went wrong</h2>
      <p className="lead">
        We couldn&apos;t load this page right now. Try reloading, or return
        home.
      </p>
      <div className="actions">
        <button
          className="button primary"
          onClick={() => reset()}
          type="button"
        >
          Try again
        </button>
        <Link className="button" href="/">
          Return home
        </Link>
      </div>
      {error.digest && <p className="status">Reference: {error.digest}</p>}
    </section>
  );
}
