# Authoring attractions (1.4.0)

The Attractions module (`ModuleId.Attractions`) is an engine: everything an attraction does is made from its `AttractionDef`.
A content package (wave 3) adds a theme with **three files and nothing else**:

| File | What goes in |
|---|---|
| `Common/Defs/Attractions/Attr_<Theme>.xml` | the `Hearth.Attractions.AttractionDef`s of the theme and their `ThingDef`s (core + at most two add-ons) |
| `tools/art/hhart/attr_<theme>.py` | the textures (`@tex("Things/HH/Attractions/<Name>", …)`) |
| `Source/Hearth/Attractions/Tests_<Theme>.cs` | suites named `attr.<theme>.*` (inside `#if HH_TESTS`), built on `AttrTestKit` |

Themes: `Shore`, `Snow`, `Wild`, `Heat`, `Underground`, `Everywhere` (file name `General`). The binding catalogue is PLAN.md §6.4
(plus #28 FishingPier). Four samples ship with the core and show every pattern: `HH_Attr_Overlook` (Watch, General),
`HH_Attr_BeachStand` (Sit, Shore), `HH_Attr_SwimArea` (Swim + staff, Shore), `HH_Attr_SnowballField` (Wander + thrown fleck, Snow).

No C# outside `Tests_<Theme>.cs`. If a theme really needs engine code, ask the owner of the core package for an additive hook.

## The AttractionDef

```xml
<Hearth.Attractions.AttractionDef>
  <defName>HH_Attr_<Name></defName>          <!-- always HH_Attr_ -->
  <label>…</label> <description>…</description>
  <pitch>One line for "Fits your map".</pitch>  <!-- optional: first sentence of the description otherwise -->
  <theme>Shore</theme>
  <tier>B</tier>                              <!-- A..D, PLAN §6.2 -->
  <techLevel>Neolithic</techLevel>
  <order>20</order>                           <!-- sort order inside the theme -->
  <offeredWhen><li>HH_Trait_Beach</li></offeredWhen>        <!-- ALL must hold -->
  <offeredWhenAny><li>HH_Trait_Coast</li><li>HH_Trait_Lake</li></offeredWhenAny>  <!-- ANY must hold -->
  <notWhen><li>HH_Trait_Space</li></notWhen>
  <hiddenWhenOffered><li>HH_Attr_NatureTrail</li></hiddenWhenOffered>  <!-- hide me when that one fits -->
  <openWhen>
    <minOutdoorTemp>12</minOutdoorTemp> <maxOutdoorTemp>45</maxOutdoorTemp>
    <noRain>true</noRain> <daylightOnly>false</daylightOnly> <nightOnly>false</nightOnly>
    <hours>6~22</hours>                       <!-- default hours, the player can change them per building -->
    <needsTrait><li>HH_Trait_SnowNow</li></needsTrait>   <!-- dynamic traits that must hold right now -->
  </openWhen>
  <buildings><li>HH_Attr_<Core></li><li>HH_Attr_<AddOn1></li><li>HH_Attr_<AddOn2></li></buildings>
  <site>
    <radius>8</radius>                        <!-- 1..15, around the core -->
    <unroofed>true</unroofed>
    <need>
      <li><kinds><li>Sand</li></kinds><min>8</min></li>
      <li><kinds><li>SwimSafe</li></kinds><min>4</min></li>
    </need>
  </site>
  <visit>
    <mode>Sit</mode>                          <!-- Sit, Watch, Wander, Swim, Interact, Bed -->
    <ticks>1500~2500</ticks> <capacity>6</capacity>
    <satisfaction>0.05</satisfaction> <scenery>0.03</scenery>
    <colonistsToo>true</colonistsToo>
    <thought>…</thought>                      <!-- default: HH_Attr_Enjoyed<Theme> -->
    <stops>4</stops> <stopTicks>180~360</stopTicks>   <!-- Wander/Swim -->
    <throwFleck>HH_Snowball</throwFleck> <finishFleck>HH_PhotoFlash</finishFleck>
    <hungerNudge>0.1</hungerNudge> <hygieneNudge>0</hygieneNudge>
    <study>false</study>                      <!-- guests add research (attr.researchPerVisit, capped per day) -->
  </visit>
  <price><silver>8</silver><per>Visit</per></price>   <!-- Visit, Hour, Free -->
  <staff><label>lifeguard</label><priceBonus>0.3</priceBonus><required>false</required></staff>
  <desire>0.5</desire> <dayTripWeight>1</dayTripWeight>
</Hearth.Attractions.AttractionDef>
```

`ConfigErrors` rejects: no core, more than two add-ons, tier not A–D, radius outside 1..15, Swim without a SwimSafe/HotSpring need,
Sit without a sittable building (`building.isSittable` on the core or an add-on), negative prices.

### Visit modes

| Mode | What the visitor does |
|---|---|
| `Watch` | stands at the core (facing it) for `ticks`; scenery bonus from the surroundings' beauty |
| `Sit` | sits on a free sittable building of the site |
| `Wander` | walks `stops` waypoints over the core and the add-ons, waits `stopTicks` at each, throws `throwFleck` at other visitors |
| `Swim` | swims between SwimSafe cells in the radius; leaves the water at once on danger (hostile, aggressive or big wild predator within 25 cells, or bleeding) with 50 % back; no "soaking wet" |
| `Interact` | like Watch, worded as using the core (a board, a counter) |
| `Bed` | an attraction bed (igloo, treehouse): `AttractionBedExtension` on the bed `ThingDef`, no day visit |

A guest pays `price` × setting `attr.priceFactor` × the building's factor (gizmo) × (1 + `staff.priceBonus` while staff is on duty),
the money goes to the ledger with the memo `Attraction: <label>`. Closing early or a swim abort refunds half (`Attraction refund: <label>`).
Colonists use attractions for free as recreation (`HH_AttractionJoy`) and get the visit thought.
Every non-bed attraction is also a day-trip draw for the purpose `HH_Purpose_Outdoors` (id `attr.<defName>`): strength = per usable site
0.6–1 by the beauty around the core × `dayTripWeight`, hours = the widest opening run of its sites, arrival spot = next to the core.

### Bed attractions

Put `Hearth.Attractions.AttractionBedExtension` on the bed `ThingDef` (`coldComfortOffset`, `heatComfortOffset`, `blockedMemories`,
`satisfaction`, `priceFactor`, `classKey`/`classLabel`/`classMult`, `roomScore`, `attraction` = the AttractionDef). The module adds
`CompAttractionBed`: the sleeper gets `HH_AttractionBedComfort` (never written into a save), listed memories are blocked, a guest's stay
counts once a day for `attractionVisits`.

## The buildings

- `defName` `HH_Attr_<Name>`, `ParentName="BuildingBase"`, `designationCategory` **`HH_Attractions`**,
  `designatorDropdown` **`HH_AttrGroup_<Theme>`** (`HH_AttrGroup_Everywhere` for General).
- `graphicData/texPath` under **`Things/HH/Attractions/`**; `Graphic_Multi` for rotatable buildings.
- Do not add the comp, the place worker or research prerequisites: the module injects `CompAttraction` on the core,
  `PlaceWorker_AttractionSite` on every building and the tier project (`HH_Attractions_1/2/3` for B/C/D) as prerequisite.
- Add-ons are placeable only near a core (or its blueprint/frame). Water add-ons (`terrainAffordanceNeeded` `Bridgeable`) stand on water.
- Sittable buildings: `building.isSittable` true (and `ThingClass` that pawns can sit on, as vanilla stools).
- `thingCategories` `BuildingsJoy`, `minifiedDef` `MinifiedThing` for small ones.

## Map traits (Attr_Traits.xml)

`HH_Trait_` + Space, Coast, Beach, Lake, River, SwimWater, HotSpring, Lava, Volcanic, Hot, Desert, Shrubland, Ice, WinterSnow,
SnowNow (dynamic), Mountain, Hills, Cave, Forest, Jungle, Grassland, Wetland, Glow, Wildlife, ClearSky, Ruins, Landmark, Pen (dynamic).

A trait holds when one source fits (`biomes`, `mutatorCategories`/`mutators`, `landmark`, `worldHint` coast/caves, or one `any`
condition) and every `all` condition, every `requires` trait and no `excludes` trait holds. Conditions count with a `counter`:
`Terrain` (cells with any of `kinds`, none of `notKinds`), `Beach`, `ThickRoof`, `CaveCells`, `Trees`, `WildAnimals`, `Snow`,
`ColdMonths`, `WarmMonths`, `HotMonths`, `MinMonthTemp`, `Things` (defNames in `things`), each between `min` and `max`.
`evidence` is the page wording (`{0} ocean cells`). New traits are allowed in a theme file if the catalogue needs one; keep them
generic and add a classifier check to `Tests_<Theme>.cs`.

### Terrain kinds

`kinds`/`notKinds` (site needs, trait conditions, terrain rules) are one [Flags] field written as `<li>` items, never a list of
lists; `attr.coverage` fails when one loads empty.

`Lava, Volcanic, HotSpring, Water, SwimSafe, Ocean, River, StillFresh, Marsh, Ice, Sand, Rock, Soil, Mud, Gravel, Glow, DeepWater, Toxic`.
The classifier decides lava (and other dangerous ground) **before** water: lava is only ever `Lava`, never swim-safe.
Modded terrain is classified from tags, affordances and names; fix a wrong one with a `Hearth.Attractions.TerrainRulesDef`
(`force` terrain → kinds, `denySwim` list, `keywords` for modded biomes) in the theme file.

## The page and the architect tab

Only attractions whose traits hold on the current map are shown (off-map ones are hidden, not greyed; the nerd setting
`attr.showAll` lists them under "More here"). The page shows: Your map (traits with evidence), Fits your map (top 5 by fit),
Built, More here. The architect tab hides while nothing is unlocked and offered. One hint per map, only after hosting started.

## Texts and translation

- English only, in the defs (`label`, `description`, `pitch`, `staff/label`, trait `label`/`evidence`). `tools/i18n/extract.py` collects
  them (`AttractionDef.pitch`, `MapTraitDef.evidence`, nested `staff.label` are registered).
- Engine strings are in `Common/Languages/English/Keyed/HH_Attractions.xml`; a theme normally needs none.
- No store or donation links in shipped files.

## Art (tools/art/hhart/attr_<theme>.py)

Follow `tools/art/README.md` and PLAN §1.6: vanilla-like top-down view, dark outline, palette from `style.P`
(`sand`, `sea`, `foam`, `snow`, `ice`, `lava`, `ember`, `basalt`, `jungle`, `moss`, `canvas_a/b`), `"multi"` for rotatable buildings
(north/east/south/west views). Build with the art tool, look at `tools/art/out/contact_sheet.png`, then run
`tools/art/needs.py` (every referenced texture exists) and `tools/placeholder_textures.py` (must create 0 placeholders).

## Tests (Source/Hearth/Attractions/Tests_<Theme>.cs)

Suites are `HearthTestSuite`s named `attr.<theme>.<what>` with `Module => ModuleId.Attractions`; the group `attr` runs them
(`tools/test_matrix.sh <label> attr`). `attr.coverage` already checks every def (texts, art path, tab, dropdown, place worker, comp)
and runs one shortened colonist visit on a painted site; it lists themes without own suites.

`AttrTestKit` (in `AttractionsTests.cs`) does the setup:

```csharp
var kept = AttrTestKit.Quiet();                       // weather/season off, hints off; restore with AttrTestKit.Restore(kept)
var st = UnlockTestState.Begin(); AttrTestKit.UnlockAll();   // st.End() in finally
var site = AttrTestKit.BuildSite(t, AttrTestKit.Def("HH_Attr_X"), out var plot);   // paints the needs, core + add-ons
var guest = AttrTestKit.Guest(t, plot);               // a visitor with silver, near the site
var run = new AttrVisitRun();
foreach (var x in AttrTestKit.Visit(site, guest, run, 6000)) yield return x;
t.Check(run.Settled && run.Outcome.Full, "…");
plot.Clear();                                         // terrain, roofs and spawned things back (in finally)
```

Also: `AttrTestKit.Colonist`, `PaintKind`, `TerrainFor`, `Spawn`, `SpotFor`, `Posted(memo)`, `Teleport`, and on 1.6+
`FindTile(biomes, coast, out biome)` + `GenerateMap(tile)` + `RemoveMap(map, home)` for biome checks. Wrap guest suites in
`GuestTestKit.WithoutGuestBrain(...)`. The kit does not paint `Lava`, `Toxic` or `DeepWater`; set those up in the suite.
Every check text is English; restore everything you change.

## Wild and Underground notes (1.4.0)

Hooks added without touching the engine (`Source/Hearth/Attractions/Ext_Wild.cs`, `Ext_Underground.cs`):

- `AttractionKite` (DefModExtension on an AttractionDef): every visitor of the site gets a kite fleck above the pawn (`fleck`, `interval`, `scale`, `height`). Used by the kite meadow.
- `AttractionNeedsTrees` + `PlaceWorker_TreesNear` (on a building def): the core or bed needs `min` trees within `radius` cells (canopy tower, treehouse bed).
- `PlaceWorker_UnderRock`: the core must stand under a natural roof (cave tour).
- Theme review lines: keys `HH.Attr.Review.<Theme>.1..3` in a NEW Keyed file `HH_Attr_<Theme>.xml`; `WildKit.ThemeReview` picks them for Wild and Underground (add a theme there to give it its own lines).
- A trail that another attraction replaces lists it in `hiddenWhenOffered` (nature trail: bog boardwalk, glow walk). A trait made only of `<all>` conditions plus `<requires>` holds on its own (dense forest = forest + 200 trees).
- Buildings that carry coloured art use `costList` only (no stuff), otherwise the stuff tint muddies the colours. A bed built on `BasicBedBase` clears `stuffCategories` and `researchPrerequisites` with `Inherit="False"`.
- Bog buildings (`terrainAffordanceNeeded` Bridgeable) are the only ones that may stand on mud and marsh.
