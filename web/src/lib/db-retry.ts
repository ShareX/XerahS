const TRANSIENT_CODES = new Set([
  "ECONNRESET",
  "ETIMEDOUT",
  "EPIPE",
  "ECONNREFUSED",
  "57P01",
  "57P02",
  "57P03",
  "08000",
  "08003",
  "08006",
]);

const TRANSIENT_MESSAGE_PATTERN =
  /connection terminated unexpectedly|connection ended unexpectedly|client has encountered a connection error|terminating connection due to administrator command|the database system is starting up|socket hang up/i;

function isTransientSingleError(error: unknown): boolean {
  if (typeof error !== "object" || error === null) return false;
  if (error instanceof Error && error.name === "ApiError") return false;
  if (
    "code" in error &&
    typeof error.code === "string" &&
    TRANSIENT_CODES.has(error.code)
  ) {
    return true;
  }
  if (
    "message" in error &&
    typeof error.message === "string" &&
    TRANSIENT_MESSAGE_PATTERN.test(error.message)
  ) {
    return true;
  }
  return false;
}

export function isTransientDatabaseConnectionError(
  error: unknown,
  depth = 0,
): boolean {
  if (depth > 3 || typeof error !== "object" || error === null) return false;
  if (isTransientSingleError(error)) return true;
  if ("cause" in error && error.cause !== undefined && error.cause !== error) {
    return isTransientDatabaseConnectionError(error.cause, depth + 1);
  }
  return false;
}

export async function withTransientDbRetry<T>(
  work: () => Promise<T>,
  maxAttempts = 2,
): Promise<T> {
  let attempt = 0;
  while (true) {
    attempt += 1;
    try {
      return await work();
    } catch (error) {
      if (
        attempt >= maxAttempts ||
        !isTransientDatabaseConnectionError(error)
      ) {
        throw error;
      }
    }
  }
}
