/** Bindings declared under `vars` in wrangler.json. */
export interface Env {
  CONTACT_API_ORIGIN: string;
  BOOKING_API_ORIGIN: string;
  ACCESS_API_ORIGIN: string;
  /**
   * The origins of the sites that call the gateway. Its own errors carry CORS headers for these, so the browser lets the
   * site read them. Keep it equal to the origins the APIs allow (`cors_allowed_origins` in infra/production/apis.tf).
   */
  ALLOWED_ORIGINS: readonly string[];
}
