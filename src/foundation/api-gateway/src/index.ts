import type { Env } from './env.ts';
import { handle } from './gateway.ts';

export default {
  fetch: (request: Request, env: Env): Promise<Response> => handle(request, env, fetch),
} satisfies ExportedHandler<Env>;
