import { asArray, asObj, num, str, type Json } from './format.ts';

export interface ReportInput {
  version: string; platform: string; arch: string; node: string;
  /** True when a token was found; the token itself and file paths are never part of a report. */
  tokenFound: boolean; ports: string[];
  health?: Json; perf?: Json; error?: string;
}

/** A text block for bug reports and platform test reports: versions, platform, connection state, timings. Contains no token, path or user name. */
export function buildReport(r: ReportInput): string {
  const lines = ['### RimBridge report', '',
    `- rimbridge-mcp ${r.version} on ${r.platform} ${r.arch}, Node ${r.node}`,
    `- Token: ${r.tokenFound ? 'found' : 'not found'}; ports tried: ${r.ports.join(', ') || 'none'}`];
  if (r.error) { lines.push(`- Bridge: not reachable (${r.error})`); return lines.join('\n'); }
  const h = asObj(r.health);
  lines.push(`- Mod ${str(h.mod_version)}; game ${str(h.game_version)}; game loaded: ${str(h.game_loaded)}; tick ${str(h.tick)}`,
    `- Fair mode ${h.fair_mode === true ? 'on' : 'off'}; stale: ${str(h.stale)}; server backend ${str(h.backend)} on port ${str(h.port)}; capture mode ${str(h.capture_mode)}`);
  const timers = asArray(asObj(asObj(r.perf).data).timers);
  const t = (name: string): string => { const x = timers.find(y => y.name === name); return x ? `avg ${num(x.avg)} ms, 95th percentile ${num(x.p95)} ms, max ${num(x.max_recent)} ms` : 'not available'; };
  lines.push(`- Cost per frame: ${t('frame_total')}`, `- Capture cycle (CPU): ${t('capture_total')}`, `- Capture cycle (wall time): ${t('capture_latency')}`);
  const slow = timers.filter(x => String(x.name).startsWith('section:') && (num(x.max_recent) ?? 0) > 10).map(x => `${str(x.name).slice(8)} ${num(x.max_recent)} ms`);
  if (slow.length) lines.push(`- Sections with a slow step (over 10 ms): ${slow.join(', ')}`);
  return lines.join('\n');
}
