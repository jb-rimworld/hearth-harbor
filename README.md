# Hearth & Harbor

Guests, hotels and hospitality for RimWorld, with the **Silverline** bank built in.

Mark a bed as a guest bed and travellers start to arrive. They check in, pay for the night, eat your food, lose silver at your
tables and leave a short, honest review. Everything is split into modules that you switch on or off per save, and every number
is a setting.

| Module | What it adds |
|---|---|
| Inn | guest beds priced by room class, a forecast of arrivals, front desk, guest wings, door policy, departure reports, renown; a pace setting (Relaxed, Standard, Busy, Custom); day tourists who come for one purpose and leave after a few hours |
| Shops & Food | Venue Sign (tavern, shop, restaurant, casino, spa, lounge, cinema, gallery, arcade), the Serving work type, shops, vending machines, market days, a kitchen with 100 dishes |
| Casino | slots, roulette, blackjack, Rimdeck poker with exact payout rates; The Lucky Thrumbo, an animated orbital casino where you gamble yourself |
| Wellness | hot tub, sauna, massage, day passes; hot tubs, pools and saunas of other mods count in a spa |
| City Life | cinema, salon, gallery, park, taxi stand, bodyguards, an arcade where guests pay per play on machines of this mod, the game and other mods |
| Attractions | 28 sights in six themes (Everywhere, Shore, Snow, Heat, Wild, Underground), offered only where the map fits: beach stand, swim area, fishing pier, guest igloo, ski slope, hot spring bath, lava deck, treehouse suite, research station, cave tour and more. Own architect tab and page ([docs/attractions.md](docs/attractions.md)) |
| Underworld | on; nothing happens until you build it. Back rooms, fight pit (bouts with guests and colonists are scored, nobody gets hurt), fence, drug lounge, smuggling, gangs, Whispers and scandals; the Underworld tab shows what each part is doing |
| Silverline | six banks, interest, loans, 17 investments, a lottery, twelve insurance policies; trades can be paid from the account (Off, Ask first or Automatically; reserve, fee, caravans, ransoms) |
| AI flavour | optional, off until you opt in: Ottoline answers bank questions, AI guest reviews, market headlines and insurance letters through a small relay (no key needed) |
| DLC extras | Royalty, Ideology and Biotech content, plus 14 traits |

How buildings open is one setting, **Unlock mode**: Guests (default; hosting guests opens things step by step, shown on the Unlocks page),
Tech level (whatever fits your colony's tech level is open at once) or Research (the research projects, as before). It does not depend
on difficulty. **Pace** sets how busy the inn gets; Busy is the overnight pace of 1.3.1. Both are in the mod settings.

With Dubs Bad Hygiene, guests use toilets, showers and baths and pay for them in venue rooms (fees and scope are settings).

Also included: the storyteller Hetty Hearthwell, two scenarios (Harbor Town, The Back Room), scenario-editor rules, three soundtrack
pieces and over a hundred sound effects.

Silverline also ships as a standalone mod. When both are active, the standalone one steps aside.

## Versions

RimWorld **1.7** is the main target and is tested in game with automated suites for every module. 1.6 and 1.5 build from the
same source and are included as best effort. The only requirement is [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077).

## Building

```bash
Source/build.sh all            # release build for 1.7, 1.6 and 1.5
Source/build.sh 1.7 --tests    # 1.7 with the in-game test harness
tools/test_matrix.sh m1        # every module's suites, each in its own game
tools/package.py               # release folders for both Workshop entries
```

`AGENTS.md` explains the layout, the module contract and the test tools. It is written for people and for AI agents who want to
change or reuse a module.

## License and credits

MIT, see `LICENSE`. Thanks to the authors whose mods inspired this one, see `CREDITS.md`. No code of other mods was copied.

This mod was built with the help of Claude Code.

<!-- github-only:start · shown on GitHub only; the release tools strip this block from the Workshop package -->
## Support

[![Like the mods? Feed the modder.](https://mods.jberger.de/kofi.png)](https://ko-fi.com/jbmods)

The mods are free and stay free. The tip jar is optional: [ko-fi.com/jbmods](https://ko-fi.com/jbmods). Missing a feature or a whole mod? [Commissions are open](https://ko-fi.com/jbmods/commissions), and whatever gets built is released for everyone.
<!-- github-only:end -->
