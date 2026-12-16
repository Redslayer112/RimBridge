import type { BridgeConfig } from './config.ts';

export type BridgeErrorKind = 'unreachable' | 'unauthorized' | 'no_game' | 'bad_response' | 'timeout' | 'not_found';

export class BridgeError extends Error {
  readonly kind: BridgeErrorKind;
  constructor(kind: BridgeErrorKind, message: string) { super(message); this.name = 'BridgeError'; this.kind = kind; }
}

/** The envelope every RimBridge JSON response is wrapped in. */
export interface Envelope<T = unknown> {
  tick: number;
  game_version?: string;
  snapshot_age_ms?: number;
  fair_mode: boolean;
  stale?: boolean;
  stale_reason?: string;
  errors?: string[];
  section_tick?: number;
  section_age_ms?: number;
  data: T;
}

export interface Health {
  ok: boolean; mod_version?: string; game_loaded: boolean; stale?: boolean; fair_mode?: boolean;
  game_version?: string; tick?: number; snapshot_age_ms?: number;
  capture_ms_last?: number; capture_ms_avg?: number; capture_ms_max?: number;
}

export class BridgeClient {
  constructor(
    private readonly cfg: BridgeConfig,
    private readonly fetchImpl: typeof fetch = fetch,
    private readonly timeoutMs = 8000,
  ) { this.current = cfg.baseUrl; }

  private current: string;
  get baseUrl(): string { return this.current; }
  get tokenSource(): string { return this.cfg.tokenSource; }

  private async request(path: string): Promise<Response> {
    if (!this.cfg.token) {
      throw new BridgeError('unauthorized',
        `No RimBridge token found (searched: ${this.cfg.tokenSource}). Starting RimWorld with the RimBridge mod creates token.txt; RIMBRIDGE_TOKEN or RIMBRIDGE_TOKEN_FILE also provide it.`);
    }
    // Candidates: the last URL that worked first, then the configured ones. Only "nothing is listening there" moves on to the next.
    const candidates = [this.current, ...[this.cfg.baseUrl, ...(this.cfg.fallbackUrls ?? [])].filter(u => u !== this.current)];
    let res: Response | undefined;
    for (const base of candidates) {
      try {
        res = await this.fetchImpl(base + path, {
          headers: { Authorization: `Bearer ${this.cfg.token}` },
          signal: AbortSignal.timeout(this.timeoutMs),
          redirect: 'error',
        });
        this.current = base;
        break;
      } catch (e) {
        const name = (e as { name?: string }).name;
        if (name === 'TimeoutError' || name === 'AbortError') {
          throw new BridgeError('timeout', `RimBridge at ${base} did not answer within ${this.timeoutMs / 1000}s. The game is frozen or still loading.`);
        }
      }
    }
    if (!res) {
      throw new BridgeError('unreachable',
        `Cannot reach RimBridge at ${this.cfg.baseUrl}${(this.cfg.fallbackUrls?.length ?? 0) > 0 ? ` (also tried ${this.cfg.fallbackUrls!.join(', ')})` : ''}. RimWorld must be running with the RimBridge mod enabled and a colony loaded. The port comes from active_port.txt, port.txt or RIMBRIDGE_PORT.`);
    }
    if (res.status === 401) {
      throw new BridgeError('unauthorized', `RimBridge rejected the token (taken from ${this.cfg.tokenSource}). token.txt holds the current token.`);
    }
    if (res.status === 503) {
      throw new BridgeError('no_game', 'RimBridge is running but no game is loaded (main menu, loading, or first snapshot not yet captured). A loaded colony is required.');
    }
    if (res.status === 404) throw new BridgeError('not_found', `RimBridge has no such endpoint: ${path.split('?')[0]}`);
    if (!res.ok) throw new BridgeError('bad_response', `RimBridge answered HTTP ${res.status} for ${path.split('?')[0]}.`);
    return res;
  }

  async getJson<T = unknown>(path: string): Promise<Envelope<T>> {
    const res = await this.request(path);
    try { return (await res.json()) as Envelope<T>; }
    catch { throw new BridgeError('bad_response', `RimBridge sent invalid JSON for ${path.split('?')[0]}.`); }
  }

  async getText(path: string): Promise<string> {
    return (await this.request(path)).text();
  }

  /** /health works even at the main menu. */
  async health(): Promise<Health> {
    const res = await this.request('/health');
    try { return (await res.json()) as Health; }
    catch { throw new BridgeError('bad_response', 'RimBridge sent invalid JSON for /health.'); }
  }
}
