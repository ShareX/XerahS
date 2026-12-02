import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it, vi } from "vitest";

import ErrorPage from "@/app/error";

describe("ErrorPage", () => {
  it("renders heading, retry button, home link, and optional digest", () => {
    const reset = vi.fn();
    const withDigest = renderToStaticMarkup(
      <ErrorPage
        error={Object.assign(new Error("boom"), { digest: "4249388235" })}
        reset={reset}
      />,
    );

    expect(withDigest).toContain("Something went wrong");
    expect(withDigest).toContain("Try again");
    expect(withDigest).toContain('href="/"');
    expect(withDigest).toContain("Return home");
    expect(withDigest).toContain("Reference: 4249388235");

    const withoutDigest = renderToStaticMarkup(
      <ErrorPage error={new Error("boom")} reset={reset} />,
    );
    expect(withoutDigest).not.toContain("Reference:");
  });
});
