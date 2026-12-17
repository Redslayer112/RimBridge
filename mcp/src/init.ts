import { createHash } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { homedir, platform } from 'node:os';
import path from 'node:path';
import { loadConfig, type Env } from './config.ts';
import { readZip, safeEntryName } from './zip.ts';

export const RELEASE_BASE = 'https://github.com/Redslayer112/RimBridge/releases/latest/download';
export const MOD_PACKAGE_ID = 'redslayer112.rimbridge';

export interface InitOptions {
  /** 'auto' registers with every agent found on the PATH. */
  agent: 'auto' | 'all' | 'claude' | 'codex';
  gameDir?: string;
  installMod: boolean;
  dryRun: boolean;
}

export interface RunResult { status: number; output: string; }

/** Everything the command touches outside the process, injectable so the behaviour is testable without a game or an agent. */
export interface InitDeps {
  env: Env;
  plat: NodeJS.Platform;
  home: string;
  isDir(p: string): boolean;
  isFile(p: string): boolean;
  readText(p: string): string | undefined;
  writeFile(p: string, data: Buffer): void;
  mkdirp(p: string): void;
  removeDir(p: string): void;
  which(cmd: string): string | undefined;
  run(cmd: string, args: string[]): RunResult;
  download(url: string): Promise<Buffer>;
  /** Command that starts this MCP server, as registered with an agent. */
  serverCommand: string[];
  serverVersion: string;
  log(line: string): void;
}

const AGENTS = { claude: 'Claude Code', codex: 'Codex' } as const;

/** Steam library folders listed in libraryfolders.vdf (the "path" entries). */
export function parseLibraryFolders(vdf: string): string[] {
  const out: string[] = [];
  for (const m of vdf.matchAll(/"path"\s+"([^"]+)"/g)) out.push(m[1]!.replace(/\\\\/g, '\\'));
  return out;
}

function steamRoots(d: InitDeps): string[] {
  const p = d.plat === 'win32' ? path.win32 : path.posix;
  const roots: string[] = [];
  if (d.plat === 'win32') {
    for (const base of [d.env['ProgramFiles(x86)'] ?? 'C:\\Program Files (x86)', d.env.ProgramFiles ?? 'C:\\Program Files']) roots.push(p.join(base, 'Steam'));
  } else if (d.plat === 'darwin') {
    roots.push(p.join(d.home, 'Library', 'Application Support', 'Steam'));
  } else {
    roots.push(p.join(d.home, '.steam', 'steam'), p.join(d.home, '.local', 'share', 'Steam'),
               p.join(d.home, '.var', 'app', 'com.valvesoftware.Steam', '.local', 'share', 'Steam'));
  }
  return roots;
}

/** The RimWorld install folder: explicit option, RIMWORLD_DIR, then the Steam libraries. */
export function findGameDir(d: InitDeps, explicit?: string): string | undefined {
  const p = d.plat === 'win32' ? path.win32 : path.posix;
  const valid = (dir: string) => d.isDir(p.join(dir, 'Mods')) || d.isDir(p.join(dir, 'RimWorldMac.app', 'Mods'));
  const candidates: string[] = [];
  if (explicit) candidates.push(explicit);
  if (d.env.RIMWORLD_DIR) candidates.push(d.env.RIMWORLD_DIR);
  for (const root of steamRoots(d)) {
    candidates.push(p.join(root, 'steamapps', 'common', 'RimWorld'));
    const vdf = d.readText(p.join(root, 'steamapps', 'libraryfolders.vdf'));
    if (vdf) for (const lib of parseLibraryFolders(vdf)) candidates.push(p.join(lib, 'steamapps', 'common', 'RimWorld'));
  }
  return candidates.find(valid);
}

export function modsDirOf(d: InitDeps, gameDir: string): string {
  const p = d.plat === 'win32' ? path.win32 : path.posix;
  return d.isDir(p.join(gameDir, 'Mods')) ? p.join(gameDir, 'Mods') : p.join(gameDir, 'RimWorldMac.app', 'Mods');
}

function installedModVersion(d: InitDeps, modsDir: string): string | undefined | null {
  const p = d.plat === 'win32' ? path.win32 : path.posix;
  const xml = d.readText(p.join(modsDir, 'RimBridge', 'About', 'About.xml'));
  if (xml === undefined) return undefined;                       // not installed
  if (!xml.includes(MOD_PACKAGE_ID)) return null;                // a different mod occupies the folder name
  return /<modVersion>\s*([^<\s]+)\s*<\/modVersion>/.exec(xml)?.[1] ?? 'unknown';
}

async function installMod(d: InitDeps, modsDir: string, dryRun: boolean): Promise<boolean> {
  const p = d.plat === 'win32' ? path.win32 : path.posix;
  const present = installedModVersion(d, modsDir);
  if (present === null) { d.log(`Mod install: refused. ${p.join(modsDir, 'RimBridge')} exists and is not RimBridge.`); return false; }
  if (dryRun) { d.log(`Mod install: would download ${RELEASE_BASE}/RimBridge.zip, verify its SHA-256 and extract it to ${p.join(modsDir, 'RimBridge')}.`); return true; }
  let zip: Buffer, sum: Buffer;
  try { [zip, sum] = await Promise.all([d.download(`${RELEASE_BASE}/RimBridge.zip`), d.download(`${RELEASE_BASE}/RimBridge.zip.sha256`)]); }
  catch (e) { d.log(`Mod install: download failed (${(e as Error).message}).`); return false; }
  const expected = /\b([0-9a-fA-F]{64})\b/.exec(sum.toString('utf8'))?.[1]?.toLowerCase();
  const actual = createHash('sha256').update(zip).digest('hex');
  if (!expected || expected !== actual) { d.log('Mod install: refused. The downloaded archive does not match its SHA-256 file.'); return false; }
  let entries;
  try { entries = readZip(zip); } catch (e) { d.log(`Mod install: refused. ${(e as Error).message}.`); return false; }
  if (!entries.length || entries.some(e => !e.name.startsWith('RimBridge/') || !safeEntryName(e.name))) { d.log('Mod install: refused. The archive layout is not the expected RimBridge folder.'); return false; }
  if (present !== undefined) d.removeDir(p.join(modsDir, 'RimBridge'));
  for (const e of entries) {
    const target = p.join(modsDir, ...e.name.split('/').filter(Boolean));
    if (e.name.endsWith('/')) d.mkdirp(target); else { d.mkdirp(p.dirname(target)); d.writeFile(target, e.data); }
  }
  d.log(`Mod install: RimBridge ${installedModVersion(d, modsDir) ?? 'unknown'} extracted to ${p.join(modsDir, 'RimBridge')} (checksum verified).`);
  return true;
}

function registerAgent(d: InitDeps, id: 'claude' | 'codex', explicit: boolean, dryRun: boolean): boolean {
  const label = AGENTS[id];
  if (!d.which(id)) { d.log(`${label}: not found on the PATH${explicit ? '. Registration failed.' : '. Skipped.'}`); return !explicit; }
  const list = d.run(id, ['mcp', 'list']);
  if (list.status === 0 && /^\s*rimbridge\b/m.test(list.output)) { d.log(`${label}: rimbridge is already registered.`); return true; }
  const args = id === 'claude'
    ? ['mcp', 'add', '--scope', 'user', 'rimbridge', '--', ...d.serverCommand]
    : ['mcp', 'add', 'rimbridge', '--', ...d.serverCommand];
  if (dryRun) { d.log(`${label}: would run: ${id} ${args.join(' ')}`); return true; }
  const r = d.run(id, args);
  if (r.status !== 0) { d.log(`${label}: registration failed (${r.output.trim().split('\n')[0] ?? 'no output'}).`); return false; }
  d.log(`${label}: rimbridge registered${id === 'claude' ? ' for the current user' : ''}.`);
  return true;
}

/** `rimbridge-mcp init`: locate the game, optionally install the mod, register the server with the installed agents. Returns the process exit code. */
export async function runInit(opts: InitOptions, d: InitDeps): Promise<number> {
  let ok = true;
  d.log(`rimbridge-mcp ${d.serverVersion} setup${opts.dryRun ? ' (dry run, nothing is changed)' : ''}`);

  const gameDir = findGameDir(d, opts.gameDir);
  let modsDir: string | undefined;
  if (gameDir) {
    modsDir = modsDirOf(d, gameDir);
    d.log(`RimWorld folder: ${gameDir}`);
  } else {
    d.log(`RimWorld folder: not found${opts.gameDir ? ` (${opts.gameDir} has no Mods folder)` : ''}. Pass --game-dir <folder> or set RIMWORLD_DIR.`);
    if (opts.installMod || opts.gameDir) ok = false;
  }

  if (modsDir && opts.installMod) ok = (await installMod(d, modsDir, opts.dryRun)) && ok;
  if (modsDir) {
    const v = installedModVersion(d, modsDir);
    if (v === undefined) d.log('Mod: not installed in the Mods folder. Run again with --install-mod, or unzip RimBridge.zip there.');
    else if (v === null) d.log('Mod: the folder Mods/RimBridge belongs to a different mod.');
    else d.log(`Mod: RimBridge ${v} installed${v === d.serverVersion ? '.' : ` (this server is ${d.serverVersion}; matching versions are recommended).`}`);
  }

  const wanted: Array<'claude' | 'codex'> = opts.agent === 'auto' || opts.agent === 'all' ? ['claude', 'codex'] : [opts.agent];
  let any = false;
  const mustExist = opts.agent === 'claude' || opts.agent === 'codex';
  for (const id of wanted) { if (d.which(id)) any = true; ok = registerAgent(d, id, mustExist, opts.dryRun) && ok; }
  if (!any && opts.agent === 'auto') d.log('No supported agent was found on the PATH. For another harness, register the stdio command "rimbridge-mcp".');

  const cfg = loadConfig(d.env, d.plat, d.home);
  d.log(cfg.token ? `Token: found (${cfg.tokenSource}).` : 'Token: not created yet. It is created when the game starts with the mod enabled.');
  d.log('Next: enable RimBridge in the game mod list, load a colony, then run "rimbridge-mcp --check".');
  return ok ? 0 : 1;
}

export function realDeps(serverVersion: string, serverCommand: string[]): InitDeps {
  const plat = platform();
  return {
    env: process.env, plat, home: homedir(),
    isDir: p => { try { return statSync(p).isDirectory(); } catch { return false; } },
    isFile: p => existsSync(p),
    readText: p => { try { return readFileSync(p, 'utf8'); } catch { return undefined; } },
    writeFile: (p, data) => writeFileSync(p, data),
    mkdirp: p => { mkdirSync(p, { recursive: true }); },
    removeDir: p => rmSync(p, { recursive: true, force: true }),
    which: cmd => {
      for (const dir of (process.env.PATH ?? '').split(path.delimiter)) {
        for (const ext of plat === 'win32' ? ['.cmd', '.exe', '.bat', ''] : ['']) {
          const f = path.join(dir, cmd + ext);
          try { if (statSync(f).isFile()) return f; } catch { /* not here */ }
        }
      }
      return undefined;
    },
    run: (cmd, args) => {
      try { return { status: 0, output: execFileSync(cmd, args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], shell: plat === 'win32', timeout: 60000 }) }; }
      catch (e) { const x = e as { status?: number; stdout?: string; stderr?: string }; return { status: x.status ?? 1, output: `${x.stdout ?? ''}${x.stderr ?? ''}` }; }
    },
    download: async url => {
      const r = await fetch(url, { redirect: 'follow', signal: AbortSignal.timeout(60000) });
      if (!r.ok) throw new Error(`${url} answered ${r.status}`);
      return Buffer.from(await r.arrayBuffer());
    },
    serverCommand, serverVersion, log: line => console.log(line),
  };
}

export function parseInitArgs(args: string[]): InitOptions | string {
  const o: InitOptions = { agent: 'auto', installMod: false, dryRun: false };
  for (let i = 0; i < args.length; i++) {
    const a = args[i]!;
    if (a === '--install-mod') o.installMod = true;
    else if (a === '--dry-run') o.dryRun = true;
    else if (a === '--agent') { const v = args[++i]; if (v !== 'claude' && v !== 'codex' && v !== 'all' && v !== 'auto') return '--agent needs one of: claude, codex, all'; o.agent = v; }
    else if (a === '--game-dir') { const v = args[++i]; if (!v) return '--game-dir needs a folder'; o.gameDir = v; }
    else return `unknown option ${a}`;
  }
  return o;
}
