# City Life (ModuleId.CityLife)

Cinema, beauty salon, gallery, park bench, taxi stand and personal security. KONZEPT 6.9, 5.19 (N43), 7, N47.
Code: `Source/Hearth/City/`, defs: `Common/Defs/City/`, texts: `Common/Languages/English/Keyed/HH_City.xml`, tests: `Source/Hearth/City/CityTests.cs` (suites `city.*`).

## What a player sees
| Thing | Needs | Colonists | Guests |
|---|---|---|---|
| **Projector screen** (`HH_ProjectorScreen`, 3x1, powered) | `HH_CityLife_1`, chairs/couches in front | watch alone (joy giver `HH_WatchScreeningJoy`) or hold a **movie night** (gathering `HH_Screening`: button on the screen, plus a dice roll every evening at 18:00) | `city.cinema`: ticket 12, one film per 4 h; a screening starts when the first viewer sits down and runs `city.cinemaShowTicks` |
| **Salon chair** (`HH_SalonChair`, a vanilla styling station subclass) | `HH_CityLife_1`; venue sign `HH_Venue_Salon` for guests | free new look (Ideology: vanilla style dialog; otherwise a random haircut option) | `city.salon`: sits down, a colonist with **HH_Serving** walks up (work giver `HH_SalonStyleWork`), is charged when the work starts: cut 25, +10 colour (Biotech/Ideology), +20 tattoo (Ideology), "Fresh look" +4 |
| **Gallery** (room with sculptures + sign `HH_Venue_Gallery`) | `HH_CityLife_1`, at least `city.galleryMinArt` (4) artworks | - | `city.gallery`: entry 10, walks past up to 5 pieces; satisfaction from the vanilla **Beauty** stat of the pieces |
| **Park bench** (`HH_ParkBench`) | nothing (free) | joy giver (open air only) | `city.park`: free, small satisfaction, more with a nice view (vanilla beauty around the bench) |
| **Taxi stand** (`HH_TaxiStand`, open sky) | `HH_CityLife_2` | - | departing guests hail a cab (fare 15, chance rises with wealth); arriving guests are set down at the stand (landing fee 6); the cab is a pod-like skyfaller (`HH_TaxiLeaving` / `HH_TaxiIncoming`) |
| **Personal security** (service, no building) | `HH_CityLife_2`, guests with wealth >= 60, an armed colonist with **HH_Hosting** | work giver `HH_BodyguardWork`: follow the guest | hire chance 0.3 (+0.4 at wealth 80+), fee = 15 % of the day budget per day, billed hourly (min 2/h); guest hurt while protected: fees refunded, satisfaction -0.3 |

Since 1.4.0 the one unlock mode `core.researchMode` decides: in Guests mode `HH_CityLife_1` opens at the ladder step Known house (15 guest points,
2 stars) and `_2` at Famous (30, 3 stars); in Tech level mode they follow the colony's tech level; in Research mode the projects are needed.
Nothing is finished quietly any more; a stored `city.researchMode` off of an old save finished both projects once at the migration.
Nothing happens on its own until something is built (N08): activities need a screen/chair/gallery/bench, taxis a stand, bodyguards a venue sign or stand on the map.

## Guest pricing (KONZEPT 6.1)
`CityPricing`: tolerance `T(W) = 0.85 + 1.65 (W/100)^1.3` times the difficulty setting `city.priceTolerance` (tier anchors 3.0 / 1.3 / 1.15 / 1.0 / 0.9 / 0.8 / 0.65),
buy chance `sigma((T q (1+eps) - m)/0.12)`, price thought after `rho = m / (T q)` (Bargain +3, Good value +1, Pricey -2, Ripped off -5; 1 point = 0.02 satisfaction).

## Money and saving
All charges go through `GuestApi.ChargeGuest` (colony till). Takings per service are kept by `CityGameComponent` (also last visit per guest and service, bodyguard contracts).
The screen's film state and the taxi stand's counters are saved in their comps. Removing the module leaves ordinary buildings behind.

## Contracts used
`GuestApi` (IsGuest/Info/Budget/ChargeGuest/AddSatisfaction), `GuestActivities.Register`, `Venues.All/At`, `CompVenueSign`, `VenueTypeDef`, `HearthTabs`, `Payments.ColonyTill`, `Ledger`, `JRand`, `HSettings`, `Caretaker`, `Guard`.
Soft: `HH_Venue_Lounge` (a lounge with a projector screen is a cinema too), `HH_VenueSign` (tests fall back to a stand-in sign when the Venues module is absent).

## Arcade (1.4.0)
- **Venue** `HH_Venue_Arcade` (purpose `HH_Purpose_Arcade`, hours 12–02, no staff needed): a room with at least `city.arcadeMinMachines` (2) play
  buildings. Own machines `HH_ArcadeCabinet` and `HH_PinballTable` (City Life, `HH_CityLife_1`), venue icon `UI/HH/City/Type_Arcade`.
- **Play buildings** (`ArcadeRules`): any building a joy giver drives, from the game, this mod or other mods, except chemical, gluttonous, reading
  and gambling joy, ingest/social-relax/meditate/skygaze/view-art/grave/music/ritual givers, beds, salon chairs and our own facilities
  (wellness, casino, projector screen). A known list covers Vanilla Furniture Expanded, VFE Spacer (screens at a fixed 2 silver), Entertaining
  Ideas and the Dubs Bad Hygiene tubs (spa class); other mods (for example Uncle Boris' Used Furniture, Blue Archive Joy Objects) go through the
  general rule. `Hearth.City.ArcadeExtension` (`exclude`, fixed `price`) opts a def out or sets its price. Dev action "Compat: list play
  buildings and fixtures".
- **Paying** (`ArcadePay`, postfix on `JoyUtility.JoyTickCheckEnd`): a guest pays once per play job after 180 ticks of play. Price: base
  `city.arcadeBasePrice` 3 (screens and socials 2, music and calm 4) × the machine's quality and power factor × the venue's price factor, clamped
  2–30 silver (45 archotech), −10 % self-service (`city.arcadeSelfService`) without a colonist with the Serving work type in the room. With one,
  guests also gain `city.arcadeAttendantBonus` (+50 %) more satisfaction. `city.arcadeOnlyPaid`: a guest who cannot pay keeps off paid machines.
- **"Paid for guests"** gizmo on every play building (and, with DBH, on toilets, showers and baths): on by default inside an arcade (tubs inside a
  spa), off elsewhere; only differences are saved (`CityData`). Colonists play for free and get the "played in an arcade" mood.
- Guests reach play buildings of foreign factions' rules (`JoyGiver_InteractBuilding.CanInteractWith` prefix) only inside open guest/venue rooms.
- Tests: `city.arcade`, `city.arcaderules`; `compat.dbh` with Dubs Bad Hygiene loaded (`tools/compat_mods.sh`). VFE and Entertaining Ideas
  were not loaded in the 1.4.0 test runs.
