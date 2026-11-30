# Hearth & Harbor

Guests, hotels and hospitality for RimWorld, with the **Silverline** bank built in.

Mark a bed as a guest bed and travellers start to arrive. They check in, pay for the night, eat your food, lose silver at your
tables and leave a short, honest review. Everything is split into modules that you switch on or off per save, and every number
is a setting.

| Module | What it adds |
|---|---|
| Inn | guest beds priced by room class, a forecast of arrivals, front desk, guest wings, door policy, departure reports, renown |
| Shops & Food | Venue Sign (tavern, shop, restaurant, casino, spa, lounge, cinema, gallery), the Serving work type, shops, vending machines, market days, a kitchen with 100 dishes |
| Casino | slots, roulette, blackjack, Rimdeck poker with exact payout rates; The Lucky Thrumbo, an animated orbital casino where you gamble yourself |
| Wellness | hot tub, sauna, massage, day passes |
| City Life | cinema, salon, gallery, park, taxi stand, bodyguards |
| Underworld | on; nothing happens until you build it. Back rooms, fight pit (bouts with guests and colonists are scored, nobody gets hurt), fence, drug lounge, smuggling, gangs, Whispers and scandals; the Underworld tab shows what each part is doing |
| Silverline | six banks, interest, loans, 17 investments, a lottery, twelve insurance policies; trades can be paid from the account (Off, Ask first or Automatically; reserve, fee, caravans, ransoms) |
| AI flavour | optional, off until you opt in: Ottoline answers bank questions, AI guest reviews, market headlines and insurance letters through a small relay (no key needed) |
| DLC extras | Royalty, Ideology and Biotech content, plus 14 traits |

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
