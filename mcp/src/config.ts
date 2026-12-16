import { existsSync, readFileSync } from 'node:fs';
import { homedir, platform } from 'node:os';
import path from 'node:path';

export type Env = Record<string, string | undefined>;

export interface BridgeConfig {
  baseUrl: string;
  /** Further candidates tried in order when baseUrl is unreachable (runtime port, port.txt, default). */
  fallbackUrls?: string[];
  /** Undefined when no token could be found; the client then reports a helpful error. */
  token: string | undefined;
  /** Where the token came from (never the token itself). Safe to show in messages. */
  tokenSource: string;
}

const LOOPBACK = new Set(['127.0.0.1', 'localhost', '::1', '[::1]']);

/** Path rules of the *target* platform (not the machine running the code), so candidate paths are the same everywhere. */
const pathFor = (plat: NodeJS.Platform) => (plat === 'win32' ? path.win32 : path.posix);

/** Folders where the RimBridge mod keeps token.txt / port.txt, per operating system. */
export function candidateDirs(env: Env, plat: NodeJS.Platform, home: string): string[] {
  const dirs: string[] = [];
  const p = pathFor(plat);
  if (env.RIMBRIDGE_CONFIG_DIR) dirs.push(env.RIMBRIDGE_CONFIG_DIR);
  const unity = ['Ludeon Studios', 'RimWorld by Ludeon Studios', 'Config', 'RimBridge'];
  if (plat === 'win32') {
    dirs.push(p.join(env.USERPROFILE ?? home, 'AppData', 'LocalLow', ...unity));
  } else if (plat === 'darwin') {
    dirs.push(p.join(home, 'Library', 'Application Support', 'RimWorld', 'Config', 'RimBridge'));
  } else {
    if (env.XDG_CONFIG_HOME) dirs.push(p.join(env.XDG_CONFIG_HOME, 'unity3d', ...unity));
    dirs.push(p.join(home, '.config', 'unity3d', ...unity));
  }
  return dirs;
}

function readTrim(file: string): string | undefined {
  try { return readFileSync(file, 'utf8').trim() || undefined; } catch { return undefined; }
}

/**
 * Resolution order. URL: RIMBRIDGE_URL, else http://127.0.0.1:<RIMBRIDGE_PORT | port.txt | 8765>.
 * Token: RIMBRIDGE_TOKEN, else RIMBRIDGE_TOKEN_FILE, else token.txt in the game's config folder.
 * The token is only ever sent to a loopback address unless RIMBRIDGE_ALLOW_REMOTE=1.
 */
export function loadConfig(env: Env = process.env, plat: NodeJS.Platform = platform(), home: string = homedir()): BridgeConfig {
  let token: string | undefined;
  let tokenSource = 'not found';
  let foundDir: string | undefined;

  if (env.RIMBRIDGE_TOKEN?.trim()) {
    token = env.RIMBRIDGE_TOKEN.trim(); tokenSource = 'environment variable RIMBRIDGE_TOKEN';
  } else if (env.RIMBRIDGE_TOKEN_FILE) {
    token = readTrim(env.RIMBRIDGE_TOKEN_FILE); tokenSource = `file ${env.RIMBRIDGE_TOKEN_FILE}`;
    if (token) foundDir = path.dirname(env.RIMBRIDGE_TOKEN_FILE);
  } else {
    for (const dir of candidateDirs(env, plat, home)) {
      const file = path.join(dir, 'token.txt');
      if (existsSync(file)) { token = readTrim(file); tokenSource = `file ${file}`; foundDir = dir; break; }
    }
  }

  // Ports in priority order. RIMBRIDGE_URL and RIMBRIDGE_PORT are explicit and used alone. Otherwise: the port the running game
  // reports (active_port.txt, written when the configured port was busy), then the configured port (port.txt), then the default.
  const validPort = (v: string | undefined): number | undefined => (v && /^\d{1,5}$/.test(v) && Number(v) > 0 && Number(v) < 65536 ? Number(v) : undefined);
  const urls: string[] = [];
  let baseUrl = env.RIMBRIDGE_URL?.trim();
  if (baseUrl) {
    urls.push(baseUrl.replace(/\/+$/, ''));
  } else if (validPort(env.RIMBRIDGE_PORT)) {
    urls.push(`http://127.0.0.1:${validPort(env.RIMBRIDGE_PORT)}`);
  } else {
    const ports = [foundDir ? validPort(readTrim(path.join(foundDir, 'active_port.txt'))) : undefined,
                   foundDir ? validPort(readTrim(path.join(foundDir, 'port.txt'))) : undefined, 8765];
    for (const p of ports) if (p !== undefined && !urls.includes(`http://127.0.0.1:${p}`)) urls.push(`http://127.0.0.1:${p}`);
  }
  baseUrl = urls[0]!;

  let host: string;
  try { host = new URL(baseUrl).hostname; } catch { throw new Error(`RIMBRIDGE_URL is not a valid URL: ${baseUrl}`); }
  if (!LOOPBACK.has(host) && env.RIMBRIDGE_ALLOW_REMOTE !== '1') {
    throw new Error(`Refusing to send the RimBridge token to non-loopback host "${host}". RimBridge listens on 127.0.0.1 only; set RIMBRIDGE_ALLOW_REMOTE=1 if you really tunnel it.`);
  }
  return { baseUrl, fallbackUrls: urls.slice(1), token, tokenSource };
}
