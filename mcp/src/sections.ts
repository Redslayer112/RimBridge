/** Data sections the RimBridge mod serves (kept in step with BridgeServer.SectionOrder in the C# project). */
export const SECTIONS = [
  'colony', 'world', 'colonists', 'threats', 'resources', 'power', 'farms', 'infrastructure', 'animals', 'map',
  'environment', 'tile', 'growth', 'access', 'maps', 'world_map', 'alerts', 'message_log', 'trade', 'quests', 'incidents', 'assignments', 'bills', 'rooms', 'conditions', 'dlc', 'logistics',
] as const;
export type Section = (typeof SECTIONS)[number];

export const SECTION_HELP: Record<Section, string> = {
  colony: 'game version, time, storyteller, DLCs, wealth, population',
  world: 'time of day and the other factions with their relations',
  colonists: 'every colonist: health, needs, mood thoughts, skills, traits, work, gear',
  threats: 'hostiles the player can currently see',
  resources: 'stored resources and rough nutrition days',
  power: 'generation, consumption and batteries',
  farms: 'growing zones and hydroponics',
  infrastructure: 'buildings, zones, rooms and research (current, available, finished)',
  animals: 'colony animals with training, prisoners and slaves',
  map: 'biome, weather and temperature of the home map',
  environment: 'room temperatures, terrain, water and pollution',
  tile: 'visible ore, trees, plants, wild animals and soil',
  growth: 'fertility growth map per crop',
  access: 'forbidden and reachable counts',
  maps: 'every loaded map',
  world_map: 'settlements, caravans and sites on the world map',
  alerts: "the game's alert list",
  message_log: 'recent letters and messages with their text',
  trade: 'open trade window offers and prices',
  quests: 'offered and active quests with reward options',
  incidents: 'queued incidents (only with fair mode off)',
  assignments: 'Assign tab: outfit, drug, food and reading policies, allowed areas and each colonist\'s assignments',
  bills: 'production bills on every workbench',
  rooms: 'rooms with quality stats and owners, and every bed with its owners',
  conditions: 'active game conditions with time left, and the calendar',
  dlc: 'Biotech, Ideology and Royalty data',
  logistics: 'defense, storage, work backlogs and food spoilage',
};

export const isSection = (s: string): s is Section => (SECTIONS as readonly string[]).includes(s);
