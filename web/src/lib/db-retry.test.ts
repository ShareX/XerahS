import { describe, expect, it, vi } from "vitest";

import {
  isTransientDatabaseConnectionError,
  withTransientDbRetry,
} from "@/lib/db-retry";
import { ApiError } from "@/lib/errors";

describe("isTransientDatabaseConnectionError", () => {
  it("detects transient socket and Postgres connection codes", () => {
    for (const code of ["ECONNRESET", "ETIMEDOUT", "57P01", "08006"]) {
      const error = Object.assign(new Error("db error"), { code });
      expect(isTransientDatabaseConnectionError(error)).toBe(true);
    }
  });

  it("detects known transient connection drop messages", () => {
    expect(
      isTransientDatabaseConnectionError(
        new Error("Connection terminated unexpectedly"),
      ),
    ).toBe(true);
    expect(
      isTransientDatabaseConnectionError(
        new Error(
          "Client has encountered a connection error and is not queryable",
        ),
      ),
    ).toBe(true);
  });

  it("checks nested cause errors", () => {
    const root = Object.assign(new Error("socket closed"), {
      code: "ECONNRESET",
    });
    const wrapped = new Error("query failed", { cause: root });
    expect(isTransientDatabaseConnectionError(wrapped)).toBe(true);
  });

  it("returns false for ApiError, ordinary SQL errors, and generic errors", () => {
    expect(
      isTransientDatabaseConnectionError(
        new ApiError(401, "authentication_required", "Sign in is required."),
      ),
    ).toBe(false);
    expect(
      isTransientDatabaseConnectionError(
        Object.assign(new Error("duplicate key"), { code: "23505" }),
      ),
    ).toBe(false);
    expect(
      isTransientDatabaseConnectionError(
        Object.assign(new Error("forbidden"), { code: "42501" }),
      ),
    ).toBe(false);
    expect(
      isTransientDatabaseConnectionError(
        Object.assign(new Error("profile_not_found"), { code: "P0002" }),
      ),
    ).toBe(false);
    expect(isTransientDatabaseConnectionError(new Error("boom"))).toBe(false);
  });
});

describe("withTransientDbRetry", () => {
  it("retries once on a transient error and returns the resolved value", async () => {
    const work = vi
      .fn<() => Promise<string>>()
      .mockRejectedValueOnce(new Error("Connection terminated unexpectedly"))
      .mockResolvedValueOnce("ok");

    await expect(withTransientDbRetry(work)).resolves.toBe("ok");
    expect(work).toHaveBeenCalledTimes(2);
  });

  it("does not retry non-transient errors", async () => {
    const work = vi
      .fn<() => Promise<string>>()
      .mockRejectedValueOnce(new Error("boom"));

    await expect(withTransientDbRetry(work)).rejects.toThrow("boom");
    expect(work).toHaveBeenCalledTimes(1);
  });

  it("rethrows after exhausting maxAttempts", async () => {
    const err = Object.assign(new Error("reset"), { code: "ECONNRESET" });
    const work = vi.fn<() => Promise<string>>().mockRejectedValue(err);

    await expect(withTransientDbRetry(work, 2)).rejects.toBe(err);
    expect(work).toHaveBeenCalledTimes(2);
  });
});
