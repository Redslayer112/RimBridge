#!/usr/bin/env node
import { serveStdio } from '@modelcontextprotocol/server/stdio';
import { BridgeClient, BridgeError } from './client.ts';
import { fileURLToPath } from 'node:url';
import { loadConfig } from './config.ts';
import { buildReport } from './report.ts';
import { parseInitArgs, parseUpdateArgs, realDeps, runInit, runUpdate } from './init.ts';
import { VERSION, createServer } from './server.ts';

const args = process.argv.slice(2);

if (args.includes('--version')) { console.log(VERSION); process.exit(0); }
if (args.includes('--help') || args.includes('-h')) {
  console.log(`rimbridge-mcp ${VERSION}: MCP server (stdio) for the RimBridge RimWorld mod. Read-only.

Usage:  rimbridge-mcp            run the server (an MCP client starts this for you)
        rimbridge-mcp init       register the server with Claude Code and Codex, locate the game, optionally install the mod
        rimbridge-mcp update     update the MCP server and the installed mod to the latest release (--check, --dry-run, --force, --game-dir)
        rimbridge-mcp --report   print a text block for bug reports and platform test reports (versions, platform, timings; no token or paths)
        rimbridge-mcp --check    test the connection to the game and print the result
        rimbridge-mcp --version

init options:  --agent claude|codex|all   limit registration to one agent (default: every agent found)
               --install-mod              download the latest RimBridge.zip, verify its SHA-256 and extract it into the Mods folder
               --game-dir <folder>        RimWorld folder (default: found in the Steam libraries, or RIMWORLD_DIR)
               --dry-run                  show the steps without changing anything

Environment (all optional; the token and port are found automatically in the game's config folder):
  RIMBRIDGE_TOKEN, RIMBRIDGE_TOKEN_FILE   the bearer token
  RIMBRIDGE_URL, RIMBRIDGE_PORT           where the bridge listens (default http://127.0.0.1:8765)
  RIMBRIDGE_CONFIG_DIR                    folder holding token.txt / port.txt
  RIMBRIDGE_ALLOW_REMOTE=1                allow a non-loopback URL (the token is sent there!)`);
  process.exit(0);
}

if (args[0] === 'init') {
  const opts = parseInitArgs(args.slice(1));
  if (typeof opts === 'string') { console.error(`rimbridge-mcp init: ${opts}`); process.exit(2); }
  const deps = realDeps(VERSION, []);
  const onPath = deps.which('rimbridge-mcp');
  deps.serverCommand = onPath ? ['rimbridge-mcp'] : [process.execPath, fileURLToPath(import.meta.url)];
  process.exit(await runInit(opts, deps));
}

if (args[0] === 'update') {
  const opts = parseUpdateArgs(args.slice(1));
  if (typeof opts === 'string') { console.error(`rimbridge-mcp update: ${opts}`); process.exit(2); }
  process.exit(await runUpdate(opts, realDeps(VERSION, [])));
}

let client: BridgeClient;
try { client = new BridgeClient(loadConfig()); }
catch (e) { console.error(`rimbridge-mcp: ${(e as Error).message}`); process.exit(2); }

if (args.includes('--report')) {
  const ports = [client.baseUrl, ...(loadConfig().fallbackUrls ?? [])].map(u => { try { return new URL(u).port || '80'; } catch { return '?'; } });
  const base = { version: VERSION, platform: process.platform, arch: process.arch, node: process.version, tokenFound: client.tokenSource !== 'not found', ports };
  try {
    const health = await client.health(); const perf = await client.getJson('/perf').catch(() => undefined);
    console.log(buildReport({ ...base, health: health as never, perf: perf as never }));
  } catch (e) { console.log(buildReport({ ...base, error: (e instanceof BridgeError ? e.message : String(e)).split(/\.\s/)[0]!.slice(0, 160) })); }
  process.exit(0);
}

if (args.includes('--check')) {
  try {
    const h = await client.health();
    console.log(`connected to ${client.baseUrl} (token from ${client.tokenSource})`);
    console.log(`mod ${h.mod_version}; game loaded: ${h.game_loaded}${h.game_loaded ? `; game ${h.game_version}; tick ${h.tick}; fair mode ${h.fair_mode ? 'ON' : 'OFF'}; stale ${h.stale ? 'YES' : 'no'}` : ''}`);
    process.exit(h.game_loaded ? 0 : 1);
  } catch (e) {
    console.error(e instanceof BridgeError ? e.message : String(e));
    process.exit(1);
  }
}

// stdout carries the protocol; every diagnostic goes to stderr.
void serveStdio(() => createServer(client), { onerror: err => console.error('rimbridge-mcp:', err.message) });
console.error(`rimbridge-mcp ${VERSION} ready (bridge ${client.baseUrl}, token from ${client.tokenSource})`);
