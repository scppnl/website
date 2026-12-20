export interface AuthSession {
  readonly email: string;
  readonly name: string | null;
  readonly expiresAt: string;
  /** Only hides UI: the APIs must enforce them. */
  readonly permissions: readonly string[];
}
