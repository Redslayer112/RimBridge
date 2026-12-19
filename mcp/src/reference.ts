/**
 * Game rules the checkup relies on, with sources, as one place of truth: the checkup imports RULES, and the reference text printed by
 * `get_game_reference` is generated from the same constants, so the two cannot disagree. Rules come from the RimWorld wiki (1.6);
 * "heuristics" are community opinions from Reddit threads and are labelled as such.
 */

export const RULES = {
  /** Mood is 0-1. Mental break ranges are fractions of each colonist's own threshold (default 35%, moved by traits). */
  defaultBreakThreshold: 0.35,
  majorBreakRatio: 4 / 7,
  extremeBreakRatio: 1 / 7,
  moodMarginWarning: 0.10,
  /** Mood moves toward its target by at most this many points per in-game hour. */
  moodRisePerHour: 12, moodFallPerHour: 8,
  /** Needs (0-1) below which a colonist is flagged. */
  starvingFood: 0.10, hungryFood: 0.20, exhaustedRest: 0.10,
  /** Nutrition per adult per day, and food-stock thresholds in days. */
  nutritionPerAdultPerDay: 1.6, nutritionStored: 1.0,
  foodDaysCritical: 2, foodDaysLow: 5, foodDaysWatch: 10,
  /** Mood effect of an awful room while sleeping, by room role. */
  awfulRoomMood: { bedroom: -2, barracks: -7 } as Record<string, number>,
  /** Hypothermia and heatstroke start this far outside a pawn's comfort range; a bare human is comfortable at about 16-26 C. */
  temperatureMarginC: 10, comfortLowC: 16, comfortHighC: 26,
  unsafeRoomLowC: 5, unsafeRoomHighC: 35,
  /** Backlog thresholds (rules of thumb). */
  backlogItems: 60, backlogRepairs: 50,
} as const;

export interface Topic { id: string; title: string; summary: string; sources: string[]; body: string }

const pct = (n: number): string => `${Math.round(n * 100)}%`;
const wiki = (page: string): string => `https://rimworldwiki.com/wiki/${page}`;

export const TOPICS: Topic[] = [
  {
    id: 'mood', title: 'Mood and mental breaks', summary: 'break thresholds, traits that move them, how fast mood changes',
    sources: [wiki('Mental_Break_Threshold'), wiki('Mental_break'), wiki('Mood')],
    body: `- Mood is a bar from 0 to 100%. Below a colonist's mental break threshold there is a risk of a mental break.
- The default threshold is ${pct(RULES.defaultBreakThreshold)}. Minor breaks start below it, major breaks below ${pct(RULES.defaultBreakThreshold * RULES.majorBreakRatio)} (4/7 of the threshold), extreme breaks below ${pct(RULES.defaultBreakThreshold * RULES.extremeBreakRatio)} (1/7 of the threshold).
- The threshold is per colonist: Iron-willed -18%, Steadfast -9%, Nervous +8%, Neurotic +8%, Very neurotic +14%, Too smart +12%, Volatile +15%. The data carries each colonist's own value (\`mood_break_min\`), so ranges are computed from it.
- Mood moves toward a target made of all thoughts, by at most +${RULES.moodRisePerHour} points per in-game hour when rising and -${RULES.moodFallPerHour} when falling. A good estimate of the target is 50% plus the sum of the thought offsets (clamped to 0-100%).
- Some breaks cannot be avoided in a happy colony (for example fire-starting sprees by pyromaniacs).`,
  },
  {
    id: 'rooms', title: 'Rooms, bedrooms and impressiveness', summary: 'which rooms affect mood, mood per stage',
    sources: [wiki('Rooms'), wiki('Thoughts/Memory_RoomStats')],
    body: `- Only some room roles give mood: bedroom, barracks, dining room, rec room, and situationally hospital and prison cell. Impressiveness (built from beauty, cleanliness, space and wealth) decides the stage. Laboratories and kitchens use cleanliness for work speed, not mood.
- Bedroom sleeping thought by stage: awful ${RULES.awfulRoomMood.bedroom}, mediocre +1, decent +2, slightly impressive +3, impressive +4, very impressive +5, extremely impressive +6, unbelievably impressive +7, wondrously impressive +8.
- Barracks (shared bedroom): awful ${RULES.awfulRoomMood.barracks}.
- Dining room and rec room: from +2 (decent) rising by 1 per stage to +8 (wondrously impressive); the thought lasts a day.
- A colonist without an assigned bed sleeps on the floor or in a shared place and gets sleeping penalties.`,
  },
  {
    id: 'food', title: 'Food and nutrition', summary: 'consumption per day, how the food-days figure is computed',
    sources: [wiki('Food'), wiki('Nutrition')],
    body: `- A baseline adult needs ${RULES.nutritionPerAdultPerDay} nutrition per day and can store ${RULES.nutritionStored.toFixed(1)}.
- "Days of food" in this project is the human-edible nutrition in storage divided by (colonists x ${RULES.nutritionPerAdultPerDay}). The checkup calls it critical under ${RULES.foodDaysCritical} days, low under ${RULES.foodDaysLow} (a rule of thumb) and worth watching under ${RULES.foodDaysWatch}.
- Rice, corn and potatoes give roughly the same food per plant per day; hay gives the most but is inedible to humans.
- Perishable food rots faster when warm. Food in transit and in unrefrigerated rooms is at risk.`,
  },
  {
    id: 'work', title: 'Work priorities', summary: 'how priorities are executed, incapability',
    sources: [wiki('Work')],
    body: `- Manual priorities run from 1 (highest) to 4 (lowest). A blank cell means the work is never done. Among equal priorities the type further left in the work tab goes first.
- All available work of one priority is done before the next. A colonist with Hauling at 1 hauls every item, even across the map, before any other task.
- A colonist never does work of a type they are incapable of (for example the Caring tag blocks Doctor work, Dumb Labor blocks hauling and cleaning, Violent blocks combat, hunting, warden work). Skill level 0 is different: the colonist can do it, very slowly and with more failures.
- In simple mode work types are on or off and there are no numbers. The checkup counts "covers a work type" as priority 1 or 2 in manual mode and as enabled in simple mode.`,
  },
  {
    id: 'temperature', title: 'Temperature', summary: 'comfort range, hypothermia and heatstroke',
    sources: [wiki('Temperature'), wiki('Comfortable_Temperature')],
    body: `- Each pawn has a minimum and a maximum comfortable temperature (a bare human is comfortable at about ${RULES.comfortLowC}-${RULES.comfortHighC} C; clothing and traits move it).
- ${RULES.temperatureMarginC} C beyond the comfort range causes hypothermia or heatstroke. Both are fatal at 100% severity and cause serious health problems before that.
- Temperature also affects thoughts, food and corpse spoilage, workbench speed and plant growth (growth slows near freezing).
- The checkup flags bedrooms, barracks, hospitals, dining rooms and prison cells below ${RULES.unsafeRoomLowC} C or above ${RULES.unsafeRoomHighC} C.`,
  },
  {
    id: 'people', title: 'Colonists, slaves and prisoners', summary: 'how the three kinds of people differ',
    sources: [wiki('Slavery'), wiki('Prisoner')],
    body: `- **Colonist** (kind \`colonist\`): a free member of the colony, fully controllable; the only kind that counts as "population".
- **Slave** (kind \`slave\`, Ideology DLC): controllable like a colonist and works for the colony, but works at 85% global work speed, has no recreation need, cannot do Warden, Hunt, Art or Research and counts as intellectual skill 0, is prone to slave rebellions and contributes 75% of the raid points of an equal colonist. Slaves are created by reducing a prisoner's will to zero.
- **Prisoner** (kind \`prisoner\`): a captive, usually a raider. Confined to a cell, does not work, has no recreation need but otherwise the same needs and mood (so breaks are possible), keeps its faction allegiance. A warden interacts with the prisoner (recruit, convert, enslave, ransom). \`resistance\` is what recruiting must lower; unwaveringly loyal prisoners cannot be recruited.
- In this project the checkup judges colonists and slaves; prisoners are listed in their own table and are not judged. Work and schedule tabs exist only for colonists and slaves.`,
  },
  {
    id: 'heuristics', title: 'Community heuristics (opinions, not game rules)', summary: 'player experience from Reddit threads',
    sources: ['https://www.reddit.com/r/RimWorld/comments/1eehrxj/whats_the_most_frequent_cause_for_your_colony/', 'https://www.reddit.com/r/RimWorld/comments/15y4qbt/when_starting_a_new_colony_whats_your_how_the/'],
    body: `These come from player discussions. They are common experience, not rules, and playstyles differ; present them as such.
- Unhappy colonies are usually unhappy about hunger, lack of sleep, lack of recreation, an ugly environment or cramped space; check these before looking for exotic causes.
- Fine meals give a small mood buff that players say can separate calm from chaos in a colony near its break threshold.
- Early colonies often fail from skipped basics: security is forgotten until the first raid, and time goes into an ideal kitchen or freezer before food production is stable.
- Players disagree about shared barracks versus single bedrooms; the numbers in the rooms topic show what each stage is worth.`,
  },
];

export const topicIds = (): string[] => TOPICS.map(t => t.id);

export function topicMd(t: Topic): string {
  return `## ${t.title}\n\n${t.body}\n\nSources: ${t.sources.join(', ')}`;
}

/** Without a topic: the list of topics. With one: its text. */
export function referenceMd(topic?: string): string {
  if (!topic) return `Game reference for RimWorld 1.6 (rules the colony checkup uses, with sources). Ask for one topic:\n\n${TOPICS.map(t => `- \`${t.id}\`: ${t.title} (${t.summary})`).join('\n')}`;
  const t = TOPICS.find(x => x.id === topic);
  return t ? topicMd(t) : `Unknown topic "${topic}". Topics: ${topicIds().join(', ')}.`;
}
