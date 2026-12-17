# Colony checkup

`get_colony_checkup` evaluates fixed rules over one consistent snapshot (a single `/all-info` request). The same data always produces the same findings; no language model is involved. Every finding has a severity (critical, warning, note), the numbers it is based on and the tool that shows more.

Rules marked *rule of thumb* are heuristics chosen for this project. All others follow documented game mechanics. Sources: the [RimWorld wiki](https://rimworldwiki.com) (Mental break threshold, Food, Rooms and Thoughts/Memory_RoomStats, Comfortable temperature, Work).

## Rules
| area | finding | rule | severity |
|---|---|---|---|
| mood | mental break | the colonist has a mental state | critical |
| mood | extreme / major / minor range | mood below 1/7, 4/7 or 1 times the colonist's own break threshold (35% by default, moved by traits; wiki: Mental break threshold) | critical, critical, warning |
| mood | within 10 points | mood at most 10 points above the threshold | warning |
| mood | heading toward a break | estimated mood target (50% plus the sum of thought offsets, clamped; rule of thumb) is near the threshold and well below the current mood | note |
| food | starving, very hungry | food need below 10% or 20% | critical, warning |
| food | stock | days of human-edible nutrition below 2, 5, 10 (1.6 nutrition per adult per day, wiki: Food); under 5 is a rule of thumb | critical, warning, note |
| food | rotting | stacks already rotting or rotting within 2 days | warning when at least 20% of perishable stacks (or 5), else note |
| health | downed, bleeding | colonist downed, or any bleeding condition | critical |
| health | needs treatment | treatable conditions; critical when nobody who is up can doctor | warning, critical |
| health | medicine | fewer medicine items than colonists (rule of thumb) or the game's own alert | warning |
| work | nobody covers a work type | no colonist at priority 1 or 2 (manual mode) or enabled (simple mode): Doctor and Cooking critical; Growing (only with farms), Hauling, Cleaning, Firefighter warning | critical, warning |
| work | single point of failure | exactly one colonist covers Doctor or Cooking in a colony of four or more | note |
| work | backlog | filth or hauling items from 60 up (rule of thumb), repairs from 50; warning when nobody covers the work or the count is doubled | warning, note |
| rooms | no bed | a colonist at home owns no bed | warning |
| rooms | awful bedroom or barracks | impressiveness stage "awful" with owners: -2 mood for a bedroom, -7 for barracks (wiki: Thoughts/Memory_RoomStats) | warning |
| rooms | temperature | bedroom, barracks, hospital, dining room or prison cell below 5 C or above 35 C (an unprotected colonist is comfortable at about 16-26 C; 10 C beyond causes hypothermia or heatstroke; wiki: Comfortable temperature) | warning |
| power | deficit | net generation below zero; critical when batteries hold under 50 Wd | warning, critical |
| power | unpowered consumers | any building that needs power and has none | note |
| production | workbench without power | bench with active bills and no power | warning |
| production | suspended bills | any suspended bill | note |
| threats | hostiles | hostiles visible; the evidence lists kinds, drafted colonists and turrets | critical |
| environment | active condition | any active game condition on the map, with hours left | warning |
| research | none selected | no current project while projects are available | note |

Colonists away from the home map (caravans) are not judged. Data hidden by fair mode is never available to the rules.

## Limits
The rules detect and quantify problems; they do not plan. Choosing between solutions (for example whom to reassign) stays with the agent. Thresholds are not tuned on a large set of colonies.
