# Inn & Hotel module (Hearth.Guests)

Guest core of Hearth & Harbor (KONZEPT chapter 5). Code: `Source/Hearth/Guests`, defs `Common/Defs/Inn`, texts
`Common/Languages/English/Keyed/HH_Inn.xml` (regenerate with `python3 tools/inn/gen_keyed.py`). Settings keys start with `inn.`.

## Who drives which guest (one brain per guest)

| Guest | Brain | Where |
|---|---|---|
| Inn guest (booked group, `LordJob_HH_GuestStay`) | the duty think tree `HH_GuestStay`: check-in → sleep → packed food → `JobGiver_HH_GuestActivity` (asks `GuestActivities.TryPick`, at most every 600 ticks) → joy → wander in the wing | `Common/Defs/Inn/Inn_AI.xml`, `GuestJobs.cs` |
| Vanilla visitor / trader group (`LordJob_VisitColony`, `LordJob_TradeWithColony`) | `Hearth.ShopsFood.GuestFallback`: every 90 ticks, idle visitors in the lord's chill toil (`LordToil_DefendPoint`) get one `GuestActivities.TryPick` offer (every 240–600 ticks per pawn) | `Source/Hearth/Venues/GuestFallback.cs` |

The fallback is ticked by `GuestFallbackModule` (ModuleId Core, no save data), so it works with the Inn module on or off and with
any activity module. `GuestFallback.Drives(p)` is false for every Inn-registered guest, so nobody is offered activities twice.
`GuestFallback.Run(map)` is idempotent per tick (the old caller in `VenueMapComp` may stay until the Venues owner removes it).

## Contract additions (GuestApi, source compatible)

- `GuestInfo.Vip` (wealth ≥ `GuestInfo.VipWealth` = 60).
- `GuestApi.Renown(map)`, `RenownStars(map)`, `Whispers(map)`, `AddRenown(map, delta, reason)`, `HasRenown`, `NeutralRenown` (50 without the Inn).
  Implemented by the Inn through the optional interface `IGuestRenownImpl` (the bridge `GuestApiBridge`).
- Whispers: while the Underworld module runs, it owns them (`Underworld.Whispers`); the Inn forwards its own increments
  (guest killed +4, arrested +5) through `GuestRegistry.AddWhispers`. Without Underworld the Inn keeps its own count.
- `GuestApi.SatisfactionChanged(pawn, delta, reason)` event, raised after every `AddSatisfaction`.

## Hooks adopted from other modules (InnModule.WireOtherModules)

- Underworld: subscribes to `Underworld.RenownDelta` → `GuestRegistry.ChangeRenown(delta, reason)`; shady stays
  (`GuestRecord.Shady`, `GuestArrivalRequest.ForceShady`; rolled for rough/outlaw factions when the underworld is unlocked) call
  `Underworld.MarkShady`; faction pick weights use `RespectableArrivalFactor` / `OutlawArrivalFactor` while the underworld is visible.
- Hospitality import: `HospitalityImport.GuestBedImported` → `InnModule.AdoptImportedBed` (sets `CompHH_GuestBed`, `MarkAdopted`);
  pending beds are adopted again on game load. `Area_HH_GuestWing(AreaManager)` and `(AreaManager, string)` exist; a wing the importer
  adds to the vanilla area list is moved into `MapComponent_HH_GuestWings` within 250 ticks (`AdoptForeignWings`).
- UI shell: `HearthUI.GuestBedProbe`, `HearthUI.RenownLine` (if nobody set it), overview section `inn.wings` (wing status lines).
- DLC shrines: `GuestInfo.PlannedLeaveTick` is re-read every 1250 ticks, so extensions and shortenings are honoured (test `inn.contracts`).

## Features of this round

- **Door policy** (5.9, N28/N29): `DoorPolicy` (saved in the register), window `Dialog_HH_DoorPolicy` (front desk gizmo, overview
  button). Factions and tech level at planning, stay kinds at planning/arrival, gender and age in the `PawnGenerationRequest`,
  xenotype and royal title by validator (8 retries, then the slot stays empty), wealth band when wealth is rolled. Returners are checked
  first. Closing the window shows a one-liner aimed at the player ("Ugh. A hippie.", "Woke, but with limits, huh?", one per filter).
- **Wing status line** (N31): `WingStatus.Lines(map)` — Bedroom / Kitchen / Restaurant (/ Bathroom with a bath mod) · est. stars.
  Shown on guest beds, the front desk, the overview page and the HearthUI overview section.
- **Front desk hours** (5.13): `inn.deskOpenHour`/`inn.deskCloseHour` (6–22). Outside them and without a host by the desk, check-in
  works as an honesty box (`inn.honestyDiscount`, −10 %).
- **Waiting and night bell thoughts** (5.13): `HH_GuestWaited`, `HH_GuestBellNobody`, `HH_GuestWaitingRoom`; given by
  `GuestThoughts.Waited` (direct call) and by the bridge on the Venues module's "nobody came" outcomes. A waiting room (seats or a
  lounge venue) lowers the waiting thought one stage and adds +1 … +4 by impressiveness.
- **Day visitors** leave at "last orders": when no venue is open now and in 30 minutes (`GuestRegistry.AnyVenueOpenSoon`). Since 1.4.0 a day group with a
  purpose asks only the venues and attractions of its purpose (`GuestRegistry.AnyPurposeOpenSoon`) and follows the leave rules below.
- **Return visits and leaving gift** (5.14): `GuestReturns.ReturnDays`, planned at departure into the arrival forecast
  (`PlannedGroup.Returning`, pawns pinned in `WorldPawns.ForcefullyKeptPawns` until they arrive or the plan is dropped);
  gift chance `Lerp(0.2, 0.9, V)`, a small item at the front desk.

## Arrival plan (balance round)

`GuestScheduler` plans groups into a 5-day forecast (`inn.forecastDays`). Rules, in the order they matter:

- **Rate** (1.3.1; since 1.4.0 this is the overnight stream only, × `Pace.NightRate`, see below) = `BaseRatePerDay (1.0) × RenownCurve × capacity × inn.arrivalRate`. Capacity is the night share (`NightCapacity(freeBeds)`: any free
  bed 0.8, two or more 1.0) plus the day-visitor share (0.3 per open venue, at most 0.6). The renown curve is flat at the low end (0.9 at renown 0,
  0.95 at 25) and grows from 50 on (1.0, 1.4 at 75, 1.8 at 100).
- **Planning by thinning.** Candidate groups fall at the rate of a house with every bed free; each is kept with the probability
  `rate(ProjectedFreeBeds(arrival)) / maxRate`. `ProjectedFreeBeds(t)` = all guest beds minus overnight guests still booked at `t` minus planned
  overnight groups (return visits included) that cover `t`. A group for tomorrow is therefore not judged by tonight's full house, and the forecast
  never books more beds than exist. The kind of a kept group (night or day) follows each side's share of the capacity at that moment.
- **Drought breaker.** If the plan has been awake for more than `clamp(1.5 / rate, 1, 15)` days without a real arrival, free capacity exists and
  nobody is due within 12 hours, one group is planned for the next hours (`Counters.DroughtBreaks`, log line `Drought breaker on …`). Pure chance or a
  plan that lost its group must not leave free beds empty for days. With a low `inn.arrivalRate` the tolerated quiet time grows with it.
- **Arrival.** A group that finds no free bed (`NoBed`), closed venues (`Closed`) or no faction waits 8 hours and tries again, three times, then it is
  dropped (and the thinning plans new ones). `SchedulerStats` counts planned / thinned / arrived / postponed / dropped; the long run prints them per day.
- The Overview page shows "Arrivals, next 24 h" (planned groups and the current rate).

Diagnostics: `MapComponent_HH_GuestScheduler.DiagLog = new List<string>()` collects one line per decision (the long run writes it to
`docs/longrun/longrun_sched.txt`). Suite `inn.forecast` also tests the projection, the drought breaker and the overview line.

## 1.1.0 additions (guests package)

- **Couples and double beds (F02/F03).** `GuestBedPricing.SlotFactor(slots)` = 1 + (f − 1)·(slots − 1), f = setting `inn.doubleBedFactor` (default 1.6): a bed with two sleeping slots earns 1.6× a single
  (shown as "double bed ×1.60" in the quote). A couple (love relation, ideology allows sharing, `GuestRegistry.CanShareBed`) is booked **together** in one double bed at the first partner's check-in
  (`GuestRegistry.AssignCouple`, file `GuestRegistry.Couples.cs`): each pays half of the bed's price in whole silver (`SplitPrice`, the first pays the larger half), no surcharge any more (the old
  `CoupleFactor` 1.3 is gone). A partner who arrives later moves into the lone guest's double bed and the price is split from then on. Without a free double bed (or when one cannot afford their half) both
  are booked separately as before. The wish (`GuestRecord.WantsDouble`, setting `inn.coupleWish`): getting the bed gives +0.06 satisfaction and the memory `HH_SleptTogether` (+2, 1 day) after the first night;
  two single beds give −0.03 and `HH_WantedDoubleBed` (−2, 0.75 day), once per stay. The guest overview problem list says "build or mark a double bed". Prices never depend on the wish.
- **Convert handling (F04).** `HandlingMode.Convert = 3` (Ideology only, `HandlingRules` in `Contracts/HandlingRules.cs` decides who may be in it and cycles Basics → Accompany → Recruit → Convert; the gizmo, the guests
  table and the guest tab all go through it). Every Hosting talk in Convert rolls the insult chance (half the recruit risk, thought `HH_GuestPreached`) and otherwise calls vanilla's
  `Pawn_IdeoTracker.IdeoConversionAttempt` with vanilla's certainty reduction (`InteractionWorker_ConvertIdeoAttempt.CertaintyReduction`) × setting `inn.convertPower`. A guest who takes on the colony's ideoligion goes
  back to Accompany (+0.05 satisfaction, log "Embraced …"). The guest tab's progress bar is `1 − certainty`. Convert never recruits at departure. A saved Convert mode without Ideology loads as Basics.
- **One bed button (F10).** `Command_HH_BedUse` (file `Guests/BedUseGizmo.cs`) replaces the Guest bed toggle and the price button: icon and name are the bed's role (Colonist / Guest bed; with RimWard also Patient / Surgery
  through `RimWard.BedApi`, see `docs/rimward.md`), a click opens a menu with a short explanation per role, a guest bed shows a price chip in the button's corner that opens the price menu. The inspect text is two lines.
  `Hearth.Shell.DevGizmos` folds our own `DEV:` buttons (casino simulation, fence loot) into one "Dev: Hearth & Harbor" button in dev mode (setting `inn.groupDevGizmos`); vanilla's are untouched.
- **Windows (F35).** `ITab_HH_Guest` (sized by `HUI.Size` every frame, collapsible Stay / Satisfaction / Money / Handling sections, flags `ui.gt.<id>`) and `Dialog_HH_DoorPolicy` (`HUI.Size(720, 760)`, collapsible sections,
  two-column check lists, debounced live preview in a sticky box, does not close on an outside click).
- Tests: `inn.couples`, `inn.convert`, `inn.beduse`, `inn.windows` (and the changed `inn.ux`).

## 1.4.0: pace, day tourists, unlock counting

- **Pace** (`core.pace`, Hearth.Core `Pace`, registered with the Inn so it heads the Inn settings page): Relaxed (default) / Standard / Busy / Custom.
  Factors are read at use, never written into other keys:

  | | Relaxed | Standard | Busy | Custom |
  |---|---|---|---|---|
  | overnight rate (and return visits) | ×0.35 | ×0.6 | ×1 | ×1 |
  | day-tourist rate | ×0.45 | ×0.7 | ×1 | ×1 |
  | days to the first guest | ×2 | ×1.5 | ×1 | ×1 |
  | spacing between groups of the same kind | 8 h | 4 h | – | – |
  | largest group | 3 | 4 | setting | setting |
  | arrival hours spread over the window | yes | yes | no | no |
  | days between underworld events | ×2 | ×1.4 | ×1 | ×1 |
  | days between market days | ×1.5 | ×1.25 | ×1 | ×1 |
  | noble stay / billeting offers go ahead | 50 % | 75 % | 100 % | 100 % |
  | smart letters | yes | yes | no | no |
  | day visitors present at once | 6 | 9 | 12 | `inn.dayMaxPresent` |

  Busy is the 1.3.1 overnight process in distribution. Smart letters: departure letters only for the first 3 stays and very good or bad
  outcomes (otherwise a message), the arrival letter only for the first group. Vanilla storyteller visitors are not paced. Start presets:
  Cozy Inn and Just work → Relaxed, Tycoon → Busy, Nerd → Custom. The settings row shows a live line ("about one new overnight group every N days").
- **Two streams.** `GuestScheduler` plans overnight groups and day groups as two independent Poisson streams (own horizon and next candidate,
  saved). The overnight stream keeps the thinning by projected free beds above.
- **Day tourists** (`DayTours.cs`, `GuestRegistry.Day.cs`): every day group has a `VisitPurposeDef` (Casino, Dine, Shop, Spa, Culture, City,
  Outdoors, Arcade; `Common/Defs/Inn/Inn_Purposes.xml`) and usually a focus (an `IDayDraw` id: a venue, the arcade, an attraction).
  - Rate: per purpose an appeal `1 − exp(−K · Σ strength of its open draws)` (K 1.0), summed with the purpose shares (`inn.dayWeight.<Purpose>`),
    × `DayBaseRatePerDay` 2.2 × renown reach × `inn.dayRate` × `inn.arrivalRate` × storyteller, with a soft saturation, × `Pace.DayRate`. At renown 10 with 1/2/3
    venues of different purposes: Relaxed 0.58/0.99/1.34 groups a day, Standard 0.91/1.54/2.09, Busy 1.30/2.20/2.98 (1.3.1: 0.28/0.55/0.55).
  - A group is planned only when its focus stays open at least 3.5 h after the expected arrival (2.5 h when it really arrives). Opening windows
    wrap past midnight (a casino 18–04 is one window). The purpose stake (`budgetDays`) gives the group enough silver for what it came for.
    A spa group may buy the day pass on its first session.
  - Leaving (`inn.dayLeaveWhenDone`, default on): when every member has done the focus, the group leaves 2–4 h later (fixed per group, shorter
    when broke); when some have, 4 h after the first; broke before doing anything, after half an hour; nothing done after 3 h ("nothing":
    counted as closed, full or too expensive). After the focus at most one secondary stop (`GuestRecord.SecondaryDone`). Stay length is clamped
    to `inn.dayStayMinHours`/`inn.dayStayMaxHours` (2/6).
  - Notices: one letter for the first day group ever, afterwards messages only for special groups (`inn.dayArrivalNotice`); one digest message a
    day (`inn.dayReportMode`), and the Guests page header shows today and yesterday with the skipped counts. VIP, scandal and critic letters stay.
  - Renown from day groups: ×0.35 of an overnight group (`inn.dayRenownShare`), at most +2 a day (`inn.dayRenownPerDayCap`).
  - Day tourists skip the front desk (`inn.dayCheckIn`, off) and do not wander the guest wing.
- **Unlock counting** (`InnUnlocks.cs`): at settlement a guest who leaves in peace adds to the colony-wide `UnlockLedger`: `overnightGuests`
  (checked in), `dayVisitors` and `dayVisits.<purpose>`, `customers` (paid by card). Guest points = overnight + 0.5 × day visitors. The ladder
  M0–M6 + underworld is in the CHANGELOG and on the Unlocks page; renown stars count at their peak. Fallback to Tech level while the Inn module is
  off or Hospitality runs alongside.
- **Paid restrooms** (Dubs Bad Hygiene, `Compat/Dbh/DbhCompat.cs`, settings `compat.dbh.*` on the Inn page, only with DBH): guests get the DBH
  bladder/hygiene needs and its toilet and wash think nodes (`compat.dbh.guestNodes`); fees toilet 2 / shower 4 / bath 8, scope
  `VenueRoomsOnly` (venue rooms and small bathrooms whose door opens into one), per-fixture "Paid for guests"; broke guests look elsewhere, an
  urgent one goes free and unhappy. Suite `compat.dbh`.
- Tests: `core.pace`, `inn.daytour.math|rate|flow|leave`, `unlock.*`, `compat.dbh`, `saveload.migration`.

## Tests

`tools/run_test.sh 'smoke,inn.*' <label>`: cleanup, contracts, dayvisit, door, enemies, fallback, forecast, handling, math, night,
nothing, payment, returns, stay, wing, wingstatus.

### The "inn.night hang" (integration round)

Not a deadlock and not Inn logic. The test profile copies Julius' prefs (autosave every day). The vanilla autosave is a synchronous
long event that only starts after its "Autosaving" screen has been drawn once; a test window that is hidden (another space,
covered by the other slots, minimized) draws no GUI frames, so the save never starts and the game idles (main thread in `kevent`)
until the window becomes visible again or the runner's 900 s timeout kills it. `inn.night` is the first suite whose waits cross the
one-day mark, so it was always the one that "hung" (venues hung the same way in m1). Proof in run `innI3`: the autosave file
appeared at the very second the stalled game was brought to the front and the suite continued.
Fix: `InnTestKit.FastTime()` (start of every inn suite) sets `Prefs.AutosaveIntervalDays = 1000` for the test profile and
`DebugViewSettings.neverForceNormalSpeed` (combat would otherwise force 1× speed). The runner should do this for all modules.
