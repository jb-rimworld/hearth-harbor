# Attractions (1.4.0, ModuleId.Attractions)

Sights that fit the map: guests pay to visit them, colonists use them for free as recreation, and every built one draws day tourists.
This page is for players and modders. To add attractions of your own, read [AUTHORING_ATTRACTIONS.md](AUTHORING_ATTRACTIONS.md).

Code: `Source/Hearth/Attractions`, defs: `Common/Defs/Attractions` (one file per theme plus `Attr_Traits.xml`, `Attr_Architect.xml`,
`Attr_Research.xml`), texts: `Keyed/HH_Attractions.xml` and `Keyed/HH_Attr_<Theme>.xml`, art: `tools/art/hhart/attr_*.py`, tests: suites `attr.*`.

## What a player sees

- **Architect tab "Attractions"** with one dropdown per theme. It shows only attractions that fit the current map and are unlocked, and it hides
  itself while there is nothing to show. Attractions that do not fit the map are hidden, not greyed out.
- **Main-tab page "Attractions"**: *Your map* (the map's traits, each with its evidence, for example "312 ocean cells"), *Fits your map*
  (the five best fits, each with the reason it fits and a Build button or the reason it is still locked), *Built* (open or closed and why,
  guest visits, colonist visits, silver earned) and a collapsed *More here* list.
- **One hint per map**: a message naming an attraction that would fit, only after the first guests came (setting `attr.hints`).
- **Guide topic** "Attractions" (after the first guest).
- Every attraction is one **core building** plus at most two **add-ons** (deck chairs, a buoy line, a bait bucket …). Add-ons are placeable
  only near a core. The core needs the right ground within its radius ("site needs" below); the placement preview says what is missing.
- **Visits**: a guest walks over, pays, and sits, watches, wanders between the buildings, swims or uses the core. Opening hours (changeable per
  building), weather and season count when the setting `attr.weatherMatters` is on. A visit cut short (closing time, danger while swimming)
  refunds half. Staff (a colonist with the Hosting work type as lifeguard or guide) raises the price.
- **Colonists** use built attractions for free and get a mood bonus for the theme ("enjoyed our beach" +4, "fun in the snow" +4, "enjoyed the
  view" +3 …); the photo spot gives "vacation photo" +3.
- **Day tourists** with the purpose "the outdoors" come for a built attraction (see `docs/inn.md`).

## Unlocking (tiers)

| Tier | Guests mode (ladder step) | Research mode | Tech level mode |
|---|---|---|---|
| A | Welcome (a guest bed or venue sign exists) | open | open |
| B | First regulars (2 guest points) | `HH_Attractions_1` "sightseeing" (300, needs Innkeeping) | open |
| C | Local buzz (10 guest points) | `HH_Attractions_2` "guided outings" (600) | open |
| D | Known house (15 guest points, 2 stars) | `HH_Attractions_3` "resort planning" (1000) | open |

In every mode the attraction's own tech level (table below) must fit the colony's tech level. The unlock mode is the core setting
`core.researchMode`; see the README.

## The catalogue (28)

Traits in *Offered when*: "A, B" = all of them, "A / B" = any of them. Every attraction is also left out on space maps.
"Site" is what the core needs within its radius. Prices are silver per visit before the price setting and the building's own factor.

### Everywhere

| Attraction | Offered when | Site (radius) | Tier | Tech | Visit | Price | Open |
|---|---|---|---|---|---|---|---|
| Overlook (viewing deck · coin telescope) | any map | (6) | A | Neolithic | watch | 3 | rain closes |
| Picnic grounds (picnic table · blanket) | any map | (6) | A | Neolithic | sit | 5 | 8 to 38 °C |
| Fire ring (stones · log bench) | any map | (6) | A | Neolithic | sit | 4 | night only |
| Photo spot (photo backdrop) | any map | (5) | A | Neolithic | watch | free | daylight |
| Animal exhibit (exhibit sign · viewing rail) | a pen with at least 2 colony animals | inside a pen or closed room (4) | B | Neolithic | watch | 4 + 2 per species (up to 6) | 6 to 22 |
| Stargazing (star platform · brass telescope) | clear skies / desert / ice | (6) | C | Medieval | watch | 6 | night only |

### Shore

| Attraction | Offered when | Site (radius) | Tier | Tech | Visit | Price | Open |
|---|---|---|---|---|---|---|---|
| Beach stand (stand · deck chair, parasol) | beach | 8 sand, 4 swim-safe water (8) | B | Neolithic | sit | 8 | from 12 °C |
| Fishing pier (pier · bait bucket) | coast / lake / river | 10 water (6) | B | Neolithic | interact | 6 | from −5 °C |
| Swim area (lifeguard tower · buoy line) | swimming water, coast / lake / river | 12 swim-safe water (8) | C | Medieval | swim | 12, +30 % with a lifeguard | from 18 °C |

### Snow

| Attraction | Offered when | Site (radius) | Tier | Tech | Visit | Price | Open |
|---|---|---|---|---|---|---|---|
| Snowball field (snow fort · scoreboard) | snowy winters | (7) | B | Neolithic | wander, in groups | 5 | while snow lies, from −30 °C |
| Polar plunge (warm-up hut · plunge hole) | ice / cold-water swimming | 3 ice or swim-safe water (6) | C | Medieval | interact | 10 | −40 to 6 °C, 7 to 21 |
| Guest igloo (igloo bed) | ice / snowy winters | (3), may stand under a roof | C | Neolithic | guest bed | night price ×1.4 | – |
| Ski slope (ski hut · lift pylon) | snowy winters, mountain / large hills | (11) | D | Industrial | wander | 20 per hour | while snow lies, 8 to 18 |

### Heat

| Attraction | Offered when | Site (radius) | Tier | Tech | Visit | Price | Open |
|---|---|---|---|---|---|---|---|
| Dune boarding (board rack) | desert | 24 sand (9) | B | Neolithic | wander | 6 | daylight, 7 to 20, up to 44 °C |
| Oasis shade (shade pavilion · lounger) | desert / shrubland / hot climate | (6) | C | Medieval | sit | 6 | from 20 °C, 8 to 20 |
| Mud bath (mud pit) | wetland / volcanic ground / hot spring | (5) | C | Neolithic | interact | 14 | from 5 °C, 8 to 21 |
| Hot spring bath (bath house) | hot spring | 4 hot-spring cells, or a steam geyser within 6 cells (6) | C | Medieval | swim | 18 | −30 to 45 °C, 6 to 23 |
| Lava deck (lava bunker) | lava / volcanic ground | 12 lava or volcanic cells (10) | D | Industrial | watch | 25 | from −30 °C, 8 to 22 |

### Wild

| Attraction | Offered when | Site (radius) | Tier | Tech | Visit | Price | Open |
|---|---|---|---|---|---|---|---|
| Wildlife hide (observation hide · bird feeder) | wildlife / forest / grassland / shrubland | (7) | B | Neolithic | watch | 10 | daylight, from −15 °C, also in rain |
| Nature trail (trail post · marker) | forest / grassland / jungle; not where the bog boardwalk or glow walk fits | (9) | B | Neolithic | wander | 5 | daylight |
| Bog boardwalk (post · plank) | bog land | 10 marsh or mud (8) | B | Neolithic | wander | 5 | from −5 °C |
| Glow walk (glow post · lantern) | glowforest | (8) | B | Neolithic | wander | 8 | night only, from −10 °C, also in rain |
| Kite meadow (kite stall · kite pole) | grassland / open fertile land | 40 soil (9) | B | Neolithic | wander | 4 | daylight, from 2 °C |
| Research station (field station · specimen table) | forest / jungle / wetland / glowing land / wildlife | (6) | C | Medieval | interact, adds research | 10 | daylight, also in rain |
| Canopy walk (bridge tower · rope bridge) | jungle / dense forest | (8), at least 5 trees within 8 cells of the tower | C | Medieval | wander | 12 | daylight, 0 to 42 °C |
| Treehouse suite (treehouse bed · rope ladder) | forest / jungle | (6), at least 3 trees within 5 cells | C | Medieval | guest bed | night price ×1.5 | – |

### Underground

| Attraction | Offered when | Site (radius) | Tier | Tech | Visit | Price | Open |
|---|---|---|---|---|---|---|---|
| Cave tour (lantern rack · cave lantern) | caves | under a natural rock roof (10) | C | Medieval | wander, guided | 16, +40 % with a guide | also in rain |
| Ruin tour (guide lectern · ruin plaque) | ancient ruins | (10) | C | Medieval | wander, guided | 18, +40 % with a guide | daylight, −10 to 45 °C |

Notes:
- "Rain closes" is the default; only the attractions marked "also in rain" stay open in rain.
- **Bed attractions** (guest igloo, treehouse suite) are guest beds like any other (mark them with the bed button). They earn the factor above
  and count as an unusual stay for the guest's satisfaction. The sleeper is comfortable in more cold (igloo −40 °C, treehouse −4 °C) or heat
  (treehouse +4 °C) and gets no "slept outside", "slept in the cold" (igloo) or "soaking wet" (treehouse) memory there.
- **Research station**: each completed guest visit adds research to the current project (setting `attr.researchPerVisit`, 15 points,
  0 = off; at most four visits a day count).
- **Swimming** (swim area, hot spring bath) stops at once when a hostile, an aggressive animal or a big wild predator comes within 25 cells,
  or when the swimmer bleeds; the guest gets half the price back.
- **Trails** exclude each other per map: a bog-land map shows the bog boardwalk, a glowforest the glow walk, instead of the nature trail.

## Map traits

A trait holds when one of its sources fits: the biome, a map feature (Odyssey mutators such as Lake, Iceberg or AncientRuins), a landmark,
the world tile (coast, caves), or a count on the map. Static traits are scanned in the background and again once a day; the dynamic ones
(snow on the ground, animal pen) every hour. The page shows the evidence.

| Trait | Holds when (any of) |
|---|---|
| coast | 150 ocean cells; a coast map feature; a coastal tile |
| beach | 40 sand cells within 3 cells of swim-safe water |
| lake | 80 cells of still fresh water; a lake, pond, oasis, headwater or lakeshore feature |
| river | 40 river cells; a river feature |
| swimming water | 60 cells of shallow, clean water (not toxic, not marsh, not deep) |
| hot spring | 6 hot-spring cells; a steam geyser; the HotSprings feature |
| lava | 10 lava cells; a lava lake, crater or flow; the lava field biome |
| volcanic ground | 200 volcanic cells; the lava field biome; lava caves, obsidian deposits |
| hot climate | at least four months averaging above 25 °C |
| desert | desert or extreme desert biome; dunes |
| shrubland | arid shrubland biome |
| ice | 150 ice cells; ice sheet, sea ice or glacial plain; iceberg, ice caves, ice dunes |
| snowy winters | at least three months below freezing; ice sheet, sea ice, tundra, glacial plain |
| snow on the ground | enough snow now (total depth 200, the vanilla snowman threshold) |
| mountain | 300 cells under a thick mountain roof; a mountainous tile; a mountain feature |
| large hills | large hills or more |
| caves | 60 walkable cells under a natural thick roof away from your buildings; a caves feature or tile |
| forest | 120 trees; temperate forest, boreal forest, tropical rainforest |
| dense forest | forest and at least 200 trees |
| jungle | tropical rainforest or tropical swamp; wild tropical plants |
| grassland | grasslands biome |
| open fertile land | 12,000 cells of soil, and no forest, jungle, wetland or ice |
| wetland | 200 marsh or mud cells; a swamp or bog biome; wetland, marshy, muddy features |
| bog land | 7,000 marsh or mud cells; a swamp or bog biome |
| glowing land / glowforest | 100 glowing cells; the glowforest biome (glowforest: the biome only) |
| wildlife | a biome with animal density 2 or more; 12 wild animals; more-animal features |
| clear skies | desert, extreme desert, ice sheet, sea ice, arid shrubland, glacial plain; a sunny feature |
| ancient ruins | scarlands; ancient ruins, garrison, warehouse, quarry, launch site or refinery features |
| landmark | the tile is a named landmark |
| animal pen | at least 2 colony animals in vanilla pens |

Cold-water swimming (snowy winters and swimming water) and space are hidden helper traits.

**Terrain** is classified once from tags, properties and names: `Lava, Volcanic, HotSpring, Water, SwimSafe, Ocean, River, StillFresh, Marsh,
Ice, Sand, Rock, Soil, Mud, Gravel, Glow, DeepWater, Toxic`. Lava and other dangerous ground are decided before water, so lava is never
swim-safe; sandstone is rock, not sand. Terrain and biomes of other mods are covered by tags and names; a wrong one is fixed with a
`Hearth.Attractions.TerrainRulesDef` (see the authoring guide).

## Settings (Attractions page of the mod settings, key prefix `attr.`)

| Key | Default | What |
|---|---|---|
| `attr.priceFactor` | 1 (follows difficulty) | multiplies every attraction price |
| `attr.priceTolerance` | 1 (follows difficulty) | how much guests accept to pay |
| `attr.desireScale` | 1 (nerd) | how strongly guests want attractions; 0 = never |
| `attr.cooldownHours` | 4 | hours before a guest visits the same attraction again |
| `attr.weatherMatters` | on | rain, cold and heat close attractions as their rules say |
| `attr.dayTrips` | on | built attractions draw day tourists |
| `attr.colonistsUse` | on | colonists use attractions as free recreation |
| `attr.hints` | on | one hint per map after the first guests |
| `attr.researchPerVisit` | 15 | research points per guest visit at a research station (0 = off, four visits a day) |
| `attr.showAll` | off (nerd) | shows attractions that do not fit the map (testing, screenshots) |

The whole module can be switched off per save on the Modules page; its buildings, tab and page then hide (built ones stay).

## For modders

- Add an attraction or a theme: [AUTHORING_ATTRACTIONS.md](AUTHORING_ATTRACTIONS.md) (defs, site needs, visit modes, art, tests).
- Contracts used: `IGuestActivity` / `GuestActivities.Register` (guest visits), `IDayDraw` / `DayDraws.Register` with purpose
  `HH_Purpose_Outdoors` (day tourists), `UnlockLedger` counter `attractionVisits`, ladder keys `attrTier:A`–`attrTier:D`.
- Guide checks of this module: `attractionBuilt`, `attractionVisited` (`Source/Hearth/UI/GuideChecksV140.cs`).
