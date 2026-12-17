import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { deflateRawSync } from 'node:zlib';
import path from 'node:path';
import { crc32, readZip, safeEntryName } from '../src/zip.ts';
import { compareVersions, findGameDir, LATEST_API, parseInitArgs, parseLibraryFolders, parseUpdateArgs, runInit, runUpdate, TAG_BASE, type InitDeps, type InitOptions, type RunResult, type UpdateOptions } from '../src/init.ts';

// ---------- zip fixtures ----------
function makeZip(files: Array<{ name: string; data: Buffer; deflate?: boolean; badCrc?: boolean }>): Buffer {
  const locals: Buffer[] = [], central: Buffer[] = []; let offset = 0;
  for (const f of files) {
    const name = Buffer.from(f.name), comp = f.deflate ? deflateRawSync(f.data) : f.data, crc = f.badCrc ? 1 : crc32(f.data);
    const lh = Buffer.alloc(30); lh.writeUInt32LE(0x04034b50, 0); lh.writeUInt16LE(20, 4); lh.writeUInt16LE(f.deflate ? 8 : 0, 8);
    lh.writeUInt32LE(crc, 14); lh.writeUInt32LE(comp.length, 18); lh.writeUInt32LE(f.data.length, 22); lh.writeUInt16LE(name.length, 26);
    const ch = Buffer.alloc(46); ch.writeUInt32LE(0x02014b50, 0); ch.writeUInt16LE(20, 4); ch.writeUInt16LE(20, 6); ch.writeUInt16LE(f.deflate ? 8 : 0, 10);
    ch.writeUInt32LE(crc, 16); ch.writeUInt32LE(comp.length, 20); ch.writeUInt32LE(f.data.length, 24); ch.writeUInt16LE(name.length, 28); ch.writeUInt32LE(offset, 42);
    locals.push(lh, name, comp); central.push(ch, name); offset += 30 + name.length + comp.length;
  }
  const cd = Buffer.concat(central), end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(files.length, 8); end.writeUInt16LE(files.length, 10); end.writeUInt32LE(cd.length, 12); end.writeUInt32LE(offset, 16);
  return Buffer.concat([...locals, cd, end]);
}

const ABOUT = (v: string) => `<ModMetaData><packageId>redslayer112.rimbridge</packageId><modVersion>${v}</modVersion></ModMetaData>`;
const goodZip = () => makeZip([
  { name: 'RimBridge/About/About.xml', data: Buffer.from(ABOUT('0.7.0')), deflate: true },
  { name: 'RimBridge/1.6/Assemblies/RimBridge.dll', data: Buffer.from('MZ-dll-bytes'.repeat(50)), deflate: true },
]);

test('zip: stored and deflate entries are read and verified', () => {
  const e = readZip(makeZip([{ name: 'a/b.txt', data: Buffer.from('hello') }, { name: 'a/c.txt', data: Buffer.from('world'.repeat(100)), deflate: true }]));
  assert.deepEqual(e.map(x => x.name), ['a/b.txt', 'a/c.txt']);
  assert.equal(e[0]!.data.toString(), 'hello'); assert.equal(e[1]!.data.length, 500);
});

test('zip: damaged checksum, truncation and non-zip input are rejected', () => {
  assert.throws(() => readZip(makeZip([{ name: 'a.txt', data: Buffer.from('x'), badCrc: true }])), /checksum/);
  assert.throws(() => readZip(Buffer.from('not a zip at all, definitely not')), /not a zip/);
  const z = goodZip(); assert.throws(() => readZip(z.subarray(0, z.length - 30)));
});

test('zip: unsafe entry names are refused (zip slip)', () => {
  for (const bad of ['../evil.dll', 'RimBridge/../../evil.dll', '/etc/passwd', 'C:/x.dll', 'a\\b.dll', 'RimBridge/..']) {
    assert.equal(safeEntryName(bad), false, bad);
    assert.throws(() => readZip(makeZip([{ name: bad, data: Buffer.from('x') }])), /unsafe name/, bad);
  }
  assert.equal(safeEntryName('RimBridge/1.6/Assemblies/RimBridge.dll'), true);
});

// ---------- fake machine ----------
interface Fake { deps: InitDeps; log: string[]; files: Map<string, Buffer>; dirs: Set<string>; ran: string[][]; downloads: string[]; }
function fake(o: { plat?: NodeJS.Platform; agents?: string[]; registered?: string[]; files?: Record<string, string>; dirs?: string[]; net?: Record<string, Buffer>; env?: Record<string, string>; failRun?: string[]; global?: boolean; serverVersion?: string } = {}): Fake {
  const plat = o.plat ?? 'linux', p = plat === 'win32' ? path.win32 : path.posix;
  const files = new Map<string, Buffer>(Object.entries(o.files ?? {}).map(([k, v]) => [k, Buffer.from(v)]));
  const dirs = new Set<string>(o.dirs ?? []); const log: string[] = [], ran: string[][] = [], downloads: string[] = [];
  const addDirs = (f: string) => { for (let d = p.dirname(f); d !== p.dirname(d); d = p.dirname(d)) dirs.add(d); };
  for (const f of files.keys()) addDirs(f);
  const deps: InitDeps = {
    env: o.env ?? {}, plat, home: plat === 'win32' ? 'C:\\Users\\u' : '/home/u',
    isDir: x => dirs.has(x), isFile: x => files.has(x), readText: x => files.get(x)?.toString('utf8'),
    writeFile: (x, d) => { files.set(x, d); addDirs(x); }, mkdirp: x => { dirs.add(x); addDirs(x); },
    removeDir: x => { for (const k of [...files.keys()]) if (k.startsWith(x + p.sep)) files.delete(k); },
    which: c => (o.agents ?? []).includes(c) ? `/bin/${c}` : undefined,
    run: (cmd, args): RunResult => {
      ran.push([cmd, ...args]);
      if (args[1] === 'list') return { status: 0, output: (o.registered ?? []).includes(cmd) ? 'rimbridge: rimbridge-mcp - connected\n' : 'No MCP servers configured.\n' };
      if ((o.failRun ?? []).includes(cmd)) return { status: 1, output: 'boom\n' };
      return { status: 0, output: '' };
    },
    download: async url => { downloads.push(url); const b = o.net?.[url]; if (!b) throw new Error('offline'); return b; },
    tempDir: () => '/tmp/rb-update', installedGlobally: o.global ?? true,
    serverCommand: ['rimbridge-mcp'], serverVersion: o.serverVersion ?? '0.7.0', log: l => log.push(l),
  };
  return { deps, log, files, dirs, ran, downloads };
}
const opts = (x: Partial<InitOptions> = {}): InitOptions => ({ agent: 'auto', installMod: false, dryRun: false, ...x });
const GAME = '/games/RimWorld';
const BASE = 'https://github.com/Redslayer112/RimBridge/releases/latest/download';
const sha = (b: Buffer) => Buffer.from(`${createHash('sha256').update(b).digest('hex')}  RimBridge.zip\n`);

test('init: finds the game in a Steam library listed in libraryfolders.vdf', () => {
  const vdf = '"libraryfolders" { "0" { "path" "/home/u/.local/share/Steam" } "1" { "path" "/mnt/games/SteamLibrary" } }';
  assert.deepEqual(parseLibraryFolders(vdf), ['/home/u/.local/share/Steam', '/mnt/games/SteamLibrary']);
  const f = fake({ files: { '/home/u/.local/share/Steam/steamapps/libraryfolders.vdf': vdf }, dirs: ['/mnt/games/SteamLibrary/steamapps/common/RimWorld/Mods'] });
  assert.equal(findGameDir(f.deps), '/mnt/games/SteamLibrary/steamapps/common/RimWorld');
  assert.equal(findGameDir(fake().deps), undefined);
  assert.equal(findGameDir(fake({ dirs: ['/x/Mods'] }).deps, '/x'), '/x');
});

test('init: registers with every agent found, with the right commands', async () => {
  const f = fake({ agents: ['claude', 'codex'] });
  assert.equal(await runInit(opts(), f.deps), 0);
  assert.deepEqual(f.ran.filter(r => r[2] !== undefined && r[1] === 'mcp' && r[2] === 'add'),
    [['claude', 'mcp', 'add', '--scope', 'user', 'rimbridge', '--', 'rimbridge-mcp'], ['codex', 'mcp', 'add', 'rimbridge', '--', 'rimbridge-mcp']]);
  assert.ok(f.log.some(l => l.startsWith('Claude Code: rimbridge registered')) && f.log.some(l => l.startsWith('Codex: rimbridge registered')));
});

test('init: an already registered server is left alone; a missing agent is skipped, or fails when it was requested', async () => {
  const a = fake({ agents: ['claude'], registered: ['claude'] });
  assert.equal(await runInit(opts(), a.deps), 0);
  assert.ok(!a.ran.some(r => r[2] === 'add')); assert.ok(a.log.some(l => /already registered/.test(l)) && a.log.some(l => l.startsWith('Codex: not found')));
  assert.equal(await runInit(opts({ agent: 'codex' }), fake({ agents: ['claude'] }).deps), 1);
  const none = fake(); assert.equal(await runInit(opts(), none.deps), 0); assert.ok(none.log.some(l => /No supported agent/.test(l)));
});

test('init: a failing registration is reported and sets the exit code', async () => {
  const f = fake({ agents: ['codex'], failRun: ['codex'] });
  assert.equal(await runInit(opts(), f.deps), 1); assert.ok(f.log.some(l => l.startsWith('Codex: registration failed (boom)')));
});

test('init: dry run changes nothing', async () => {
  const zip = goodZip();
  const f = fake({ agents: ['claude'], dirs: [`${GAME}/Mods`], net: { [`${BASE}/RimBridge.zip`]: zip, [`${BASE}/RimBridge.zip.sha256`]: sha(zip) } });
  assert.equal(await runInit(opts({ gameDir: GAME, installMod: true, dryRun: true }), f.deps), 0);
  assert.ok(!f.ran.some(r => r[2] === 'add') && f.downloads.length === 0 && f.files.size === 0);
  assert.ok(f.log.some(l => l.startsWith('Claude Code: would run: claude mcp add')) && f.log.some(l => l.startsWith('Mod install: would download')));
});

test('init --install-mod: downloads, verifies the checksum and extracts into Mods/RimBridge', async () => {
  const zip = goodZip();
  const f = fake({ dirs: [`${GAME}/Mods`], net: { [`${BASE}/RimBridge.zip`]: zip, [`${BASE}/RimBridge.zip.sha256`]: sha(zip) } });
  assert.equal(await runInit(opts({ gameDir: GAME, installMod: true }), f.deps), 0);
  assert.ok(f.files.get(`${GAME}/Mods/RimBridge/1.6/Assemblies/RimBridge.dll`)!.length > 100);
  assert.ok(f.log.some(l => l.includes('RimBridge 0.7.0 extracted')) && f.log.some(l => l === 'Mod: RimBridge 0.7.0 installed.'));
});

test('init --install-mod: a checksum mismatch, a hostile archive or a foreign folder is refused and nothing is written', async () => {
  const zip = goodZip(), other = Buffer.from('other');
  const bad = fake({ dirs: [`${GAME}/Mods`], net: { [`${BASE}/RimBridge.zip`]: zip, [`${BASE}/RimBridge.zip.sha256`]: sha(other) } });
  assert.equal(await runInit(opts({ gameDir: GAME, installMod: true }), bad.deps), 1);
  assert.ok(bad.log.some(l => /does not match its SHA-256/.test(l))); assert.equal(bad.files.size, 0);

  const evil = makeZip([{ name: 'RimBridge/../../evil.dll', data: Buffer.from('x') }]);
  const e = fake({ dirs: [`${GAME}/Mods`], net: { [`${BASE}/RimBridge.zip`]: evil, [`${BASE}/RimBridge.zip.sha256`]: sha(evil) } });
  assert.equal(await runInit(opts({ gameDir: GAME, installMod: true }), e.deps), 1); assert.equal(e.files.size, 0);

  const wrongLayout = makeZip([{ name: 'Other/file.txt', data: Buffer.from('x') }]);
  const w = fake({ dirs: [`${GAME}/Mods`], net: { [`${BASE}/RimBridge.zip`]: wrongLayout, [`${BASE}/RimBridge.zip.sha256`]: sha(wrongLayout) } });
  assert.equal(await runInit(opts({ gameDir: GAME, installMod: true }), w.deps), 1); assert.equal(w.files.size, 0);

  const foreign = fake({ files: { [`${GAME}/Mods/RimBridge/About/About.xml`]: '<ModMetaData><packageId>someone.else</packageId></ModMetaData>' }, net: { [`${BASE}/RimBridge.zip`]: zip, [`${BASE}/RimBridge.zip.sha256`]: sha(zip) } });
  assert.equal(await runInit(opts({ gameDir: GAME, installMod: true }), foreign.deps), 1); assert.equal(foreign.downloads.length, 0);
});

test('init: an offline download is a clear failure, not a crash; an existing install is replaced without stale files', async () => {
  const f = fake({ dirs: [`${GAME}/Mods`] });
  assert.equal(await runInit(opts({ gameDir: GAME, installMod: true }), f.deps), 1); assert.ok(f.log.some(l => /download failed \(offline\)/.test(l)));
  const zip = goodZip();
  const g = fake({ files: { [`${GAME}/Mods/RimBridge/About/About.xml`]: ABOUT('0.4.0'), [`${GAME}/Mods/RimBridge/old.dll`]: 'stale' }, net: { [`${BASE}/RimBridge.zip`]: zip, [`${BASE}/RimBridge.zip.sha256`]: sha(zip) } });
  assert.equal(await runInit(opts({ gameDir: GAME, installMod: true }), g.deps), 0);
  assert.ok(!g.files.has(`${GAME}/Mods/RimBridge/old.dll`)); assert.match(g.files.get(`${GAME}/Mods/RimBridge/About/About.xml`)!.toString(), /0\.7\.0/);
});

test('init: reports the installed mod version and a mismatch with this server', async () => {
  const f = fake({ files: { [`${GAME}/Mods/RimBridge/About/About.xml`]: ABOUT('0.4.0') } });
  await runInit(opts({ gameDir: GAME }), f.deps);
  assert.ok(f.log.some(l => l.includes('RimBridge 0.4.0 installed (this server is 0.7.0')));
  const g = fake({ dirs: [`${GAME}/Mods`] }); await runInit(opts({ gameDir: GAME }), g.deps);
  assert.ok(g.log.some(l => l.startsWith('Mod: not installed')));
});

test('init: a missing game folder is reported; it is an error only when the user asked for it', async () => {
  const a = fake({ agents: ['claude'] }); assert.equal(await runInit(opts(), a.deps), 0); assert.ok(a.log.some(l => l.startsWith('RimWorld folder: not found')));
  assert.equal(await runInit(opts({ installMod: true }), fake().deps), 1);
  assert.equal(await runInit(opts({ gameDir: '/nowhere' }), fake().deps), 1);
});

test('init: argument parsing', () => {
  assert.deepEqual(parseInitArgs(['--install-mod', '--dry-run', '--agent', 'codex', '--game-dir', '/g']), { agent: 'codex', installMod: true, dryRun: true, gameDir: '/g' });
  assert.equal(parseInitArgs([]) && (parseInitArgs([]) as InitOptions).agent, 'auto');
  for (const bad of [['--agent', 'vim'], ['--agent'], ['--game-dir'], ['--nope']]) assert.equal(typeof parseInitArgs(bad), 'string', bad.join(' '));
});

// ---------- update ----------
const release = (v: string) => Buffer.from(JSON.stringify({ tag_name: `v${v}` }));
const uopts = (x: Partial<UpdateOptions> = {}): UpdateOptions => ({ dryRun: false, check: false, force: false, ...x });
const tgzBytes = Buffer.from('fake-tgz-bytes');
const net = (v: string, zip: Buffer = goodZip(), tgz: Buffer = tgzBytes, tgzSum: Buffer = sha(tgz)) => ({
  [LATEST_API]: release(v),
  [`${TAG_BASE}/v${v}/rimbridge-mcp.tgz`]: tgz, [`${TAG_BASE}/v${v}/rimbridge-mcp.tgz.sha256`]: tgzSum,
  [`${TAG_BASE}/v${v}/RimBridge.zip`]: zip, [`${TAG_BASE}/v${v}/RimBridge.zip.sha256`]: sha(zip),
});

test('update: version comparison is numeric', () => {
  assert.ok(compareVersions('0.7.0', '0.10.0') < 0); assert.ok(compareVersions('1.0', '0.9.9') > 0); assert.equal(compareVersions('0.7', '0.7.0'), 0);
});

test('update: nothing to do when both are current; --check only reports', async () => {
  const f = fake({ files: { [`${GAME}/Mods/RimBridge/About/About.xml`]: ABOUT('0.7.0') }, net: net('0.7.0') });
  assert.equal(await runUpdate(uopts({ gameDir: GAME }), f.deps), 0); assert.ok(f.log.includes('Everything is up to date.')); assert.equal(f.ran.length, 0);
  const g = fake({ files: { [`${GAME}/Mods/RimBridge/About/About.xml`]: ABOUT('0.5.0') }, net: net('0.7.1'), serverVersion: '0.5.0' });
  assert.equal(await runUpdate(uopts({ gameDir: GAME, check: true }), g.deps), 0);
  assert.ok(g.log.some(l => l.startsWith('Update available: MCP server and mod'))); assert.equal(g.ran.length, 0); assert.equal(g.downloads.length, 1);   // only the release lookup
});

test('update: the server tarball is verified, then installed with npm; the older mod is replaced from the same tag', async () => {
  const f = fake({ files: { [`${GAME}/Mods/RimBridge/About/About.xml`]: ABOUT('0.5.0'), [`${GAME}/Mods/RimBridge/old.dll`]: 'stale' }, net: net('0.7.1'), serverVersion: '0.7.0' });
  assert.equal(await runUpdate(uopts({ gameDir: GAME }), f.deps), 0);
  assert.deepEqual(f.ran, [['npm', 'install', '-g', '/tmp/rb-update/rimbridge-mcp.tgz']]);
  assert.deepEqual(f.files.get('/tmp/rb-update/rimbridge-mcp.tgz'), tgzBytes);
  assert.ok(f.downloads.every(u => u === LATEST_API || u.startsWith(`${TAG_BASE}/v0.7.1/`)), 'assets come from the exact tag, not from "latest"');
  assert.ok(!f.files.has(`${GAME}/Mods/RimBridge/old.dll`)); assert.ok(f.log.some(l => l.startsWith('MCP server: updated to 0.7.1')) && f.log.some(l => l.startsWith('Mod: close RimWorld')));
});

test('update: a checksum mismatch, a failing npm, a source checkout and a failed lookup are reported and change nothing', async () => {
  const bad = fake({ net: net('0.7.1', goodZip(), tgzBytes, sha(Buffer.from('other'))) });
  assert.equal(await runUpdate(uopts(), bad.deps), 1); assert.ok(bad.log.some(l => /does not match its SHA-256/.test(l))); assert.equal(bad.ran.length, 0);
  const npmFail = fake({ net: net('0.7.1'), failRun: ['npm'] });
  assert.equal(await runUpdate(uopts(), npmFail.deps), 1); assert.ok(npmFail.log.some(l => /npm install failed: boom/.test(l)));
  const src = fake({ net: net('0.7.1'), global: false });
  assert.equal(await runUpdate(uopts(), src.deps), 0); assert.ok(src.log.some(l => /source checkout/.test(l))); assert.equal(src.ran.length, 0);
  const off = fake(); assert.equal(await runUpdate(uopts(), off.deps), 1); assert.ok(off.log.some(l => /lookup failed/.test(l)));
  const weird = fake({ net: { [LATEST_API]: Buffer.from('{"tag_name":"nightly"}') } }); assert.equal(await runUpdate(uopts(), weird.deps), 1);
});

test('update: dry run downloads nothing but the release lookup; --force reinstalls; a missing mod is only reported', async () => {
  const d = fake({ files: { [`${GAME}/Mods/RimBridge/About/About.xml`]: ABOUT('0.5.0') }, net: net('0.7.1') });
  assert.equal(await runUpdate(uopts({ gameDir: GAME, dryRun: true }), d.deps), 0);
  assert.equal(d.downloads.length, 1); assert.equal(d.ran.length, 0); assert.ok(d.log.some(l => l.startsWith('MCP server: would download')) && d.log.some(l => l.startsWith('Mod install: would download')));
  const forced = fake({ files: { [`${GAME}/Mods/RimBridge/About/About.xml`]: ABOUT('0.7.0') }, net: net('0.7.0') });
  assert.equal(await runUpdate(uopts({ gameDir: GAME, force: true }), forced.deps), 0); assert.equal(forced.ran.length, 1);
  const none = fake({ dirs: [`${GAME}/Mods`], net: net('0.7.0') });
  assert.equal(await runUpdate(uopts({ gameDir: GAME }), none.deps), 0); assert.ok(none.log.some(l => l.startsWith('Mod: not installed')));
});

test('update: argument parsing', () => {
  assert.deepEqual(parseUpdateArgs(['--check', '--force', '--dry-run', '--game-dir', '/g']), { dryRun: true, check: true, force: true, gameDir: '/g' });
  for (const bad of [['--game-dir'], ['--install-mod']]) assert.equal(typeof parseUpdateArgs(bad), 'string');
});
