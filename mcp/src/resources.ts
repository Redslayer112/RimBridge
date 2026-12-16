import { ResourceTemplate, type McpServer } from '@modelcontextprotocol/server';
import type { BridgeClient } from './client.ts';
import { SECTIONS, SECTION_HELP, isSection } from './sections.ts';

/** Every section as a readable resource (rimbridge://section/<name>) so clients can attach live state as context. */
export function registerResources(server: McpServer, client: BridgeClient): void {
  server.registerResource('section', new ResourceTemplate('rimbridge://section/{name}', {
    list: async () => ({
      resources: SECTIONS.map(name => ({ uri: `rimbridge://section/${name}`, name, title: `RimBridge: ${name}`, description: SECTION_HELP[name], mimeType: 'text/markdown' })),
    }),
    complete: { name: (value: string) => SECTIONS.filter(s => s.startsWith(value)) },
  }), {
    title: 'RimBridge section',
    description: 'A live section of the RimWorld colony state as markdown.',
    mimeType: 'text/markdown',
  }, async (uri, variables) => {
    const raw = variables.name;
    const name = Array.isArray(raw) ? raw[0] ?? '' : raw ?? '';
    if (!isSection(name)) throw new Error(`Unknown RimBridge section "${name}". Valid: ${SECTIONS.join(', ')}`);
    return { contents: [{ uri: uri.href, mimeType: 'text/markdown', text: await client.getText(`/${name}?format=md`) }] };
  });

  server.registerResource('health', 'rimbridge://health', {
    title: 'RimBridge status', description: 'Connection, freshness and fair-mode status.', mimeType: 'application/json',
  }, async uri => ({ contents: [{ uri: uri.href, mimeType: 'application/json', text: JSON.stringify(await client.health()) }] }));
}
