// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>The six dropdowns of the Attractions architect tab and the groups of the Attractions page.</summary>
    public enum AttractionTheme { Shore, Snow, Wild, Heat, Underground, Everywhere }

    /// <summary>How a visitor uses an attraction (one JobDriver, one branch per mode). Bed = an attraction bed (treehouse, igloo): no day visit.</summary>
    public enum VisitMode { Sit, Watch, Wander, Swim, Interact, Bed }

    /// <summary>What the price is for: one visit, one hour on the site, or nothing.</summary>
    public enum PricePer { Visit, Hour, Free }

    /// <summary>
    /// One attraction (1.4.0 PLAN §1.4/§6.4, S6 §4.1): where it is offered (map traits), when it is open, its buildings (first = core, at most two
    /// add-ons), how guests use it, what it costs, its tier (A–D) and tech level. Everything else is generic engine code: the comp, the place worker,
    /// the guest activity, the visit job and the page are made from this def. Wave 3 content agents only write these defs (see docs/AUTHORING_ATTRACTIONS.md).
    /// </summary>
    public class AttractionDef : Def
    {
        public AttractionTheme theme = AttractionTheme.Everywhere;
        /// <summary>Unlock tier "A".."D" (Guests mode: the ladder's attrTier step; Research mode: HH_Attractions_1/2/3 for B/C/D; Tech level: the tech level).</summary>
        public string tier = "A";
        /// <summary>The colony needs this tech level (any finished research of it) in every unlock mode.</summary>
        public TechLevel techLevel = TechLevel.Neolithic;
        /// <summary>One line for the page ("Fits your map"). Optional; the description's first sentence is used without it.</summary>
        public string pitch;
        /// <summary>Offered only when ALL of these traits hold on the map. Empty = no condition (general pool).</summary>
        public List<MapTraitDef> offeredWhen = new List<MapTraitDef>();
        /// <summary>Offered only when ANY of these traits holds (empty = no condition).</summary>
        public List<MapTraitDef> offeredWhenAny = new List<MapTraitDef>();
        /// <summary>Never offered while one of these traits holds (space maps, …).</summary>
        public List<MapTraitDef> notWhen = new List<MapTraitDef>();
        /// <summary>Hidden on maps where one of these attractions is offered (trails: the bog boardwalk replaces the nature trail on wetland maps).</summary>
        public List<AttractionDef> hiddenWhenOffered = new List<AttractionDef>();
        public OpenRules openWhen = new OpenRules();
        /// <summary>First = the core building (carries the comp, the site and the visits); the others are optional add-ons (at most two).</summary>
        public List<ThingDef> buildings = new List<ThingDef>();
        public AttractionSite site = new AttractionSite();
        public AttractionVisit visit = new AttractionVisit();
        public AttractionPrice price = new AttractionPrice();
        /// <summary>Optional staff (lifeguard, guide): a colonist on duty at the site raises the price by <see cref="AttractionStaff.priceBonus"/>.</summary>
        public AttractionStaff staff;
        /// <summary>Base guest interest (0.5 = like a gallery). Multiplied by the price sense, the distance and the setting attr.desireScale.</summary>
        public float desire = 0.5f;
        /// <summary>Relative weight as a reason for a day trip (IDayDraw.Weight).</summary>
        public float dayTripWeight = 1f;
        /// <summary>Kept for a later renown term (S6 §6.5); no effect in 1.4.0.</summary>
        public float renownDraw;
        /// <summary>Sort order inside a theme.</summary>
        public int order = 100;

        [Unsaved] public string ActivityId;

        public ThingDef Core => buildings != null && buildings.Count > 0 ? buildings[0] : null;
        public IEnumerable<ThingDef> AddOns { get { if (buildings != null) for (int i = 1; i < buildings.Count; i++) if (buildings[i] != null) yield return buildings[i]; } }
        public int TierIndex => string.IsNullOrEmpty(tier) ? 0 : Mathf.Clamp(char.ToUpperInvariant(tier[0]) - 'A', 0, 3);
        public string TierLetter => ((char)('A' + TierIndex)).ToString();
        public bool IsBed => visit != null && visit.mode == VisitMode.Bed;
        public Money ReferencePrice => Money.FromSilver(price.reference > 0 ? price.reference : Math.Max(1, price.silver));

        public string Pitch
        {
            get
            {
                if (!pitch.NullOrEmpty()) return pitch;
                if (description.NullOrEmpty()) return "";
                int dot = description.IndexOf(". ", StringComparison.Ordinal);
                return dot > 0 ? description.Substring(0, dot + 1) : description;
            }
        }

        public override void ResolveReferences()
        {
            base.ResolveReferences();
            ActivityId = "attr." + defName;
            if (offeredWhen == null) offeredWhen = new List<MapTraitDef>();
            if (offeredWhenAny == null) offeredWhenAny = new List<MapTraitDef>();
            if (notWhen == null) notWhen = new List<MapTraitDef>();
            if (hiddenWhenOffered == null) hiddenWhenOffered = new List<AttractionDef>();
            if (buildings == null) buildings = new List<ThingDef>();
            buildings.RemoveAll(b => b == null);
            if (openWhen == null) openWhen = new OpenRules();
            if (site == null) site = new AttractionSite();
            if (visit == null) visit = new AttractionVisit();
            if (price == null) price = new AttractionPrice();
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (var e in base.ConfigErrors()) yield return e;
            if (buildings == null || buildings.Count == 0) yield return "AttractionDef needs at least the core building in <buildings>";
            else if (buildings.Count > 3) yield return "AttractionDef: one core building and at most two add-ons (has " + buildings.Count + ")";
            if (string.IsNullOrEmpty(tier) || "ABCDabcd".IndexOf(tier[0]) < 0) yield return "AttractionDef: tier must be A, B, C or D";
            if (site != null && (site.radius < 1 || site.radius > 15)) yield return "AttractionDef: site radius must be 1..15";
            if (visit != null && visit.capacity < 1) yield return "AttractionDef: visit capacity must be ≥ 1";
            if (visit != null && visit.mode == VisitMode.Swim && (site?.need == null || !site.need.Exists(n => n.Has(TerrainKind.SwimSafe) || n.Has(TerrainKind.HotSpring))))
                yield return "AttractionDef: Swim needs a site need of SwimSafe (or HotSpring) cells";
            if (visit != null && visit.mode == VisitMode.Sit && buildings != null && buildings.Count > 0 && !buildings.Exists(b => b.building != null && b.building.isSittable))
                yield return "AttractionDef: Sit needs a sittable building (core or add-on with building.isSittable)";
            if (price != null && price.per != PricePer.Free && price.silver < 0) yield return "AttractionDef: negative price";
        }
    }

    /// <summary>When a built attraction is open (dynamic). A failing rule shows as "Closed: …" on the building and the page.</summary>
    public class OpenRules
    {
        public float minOutdoorTemp = -999f, maxOutdoorTemp = 999f;
        /// <summary>Closed in rain/snowfall and outdoor-spoiling conditions (vanilla JoyUtility.EnjoyableOutsideNow).</summary>
        public bool noRain = true;
        public bool daylightOnly, nightOnly;
        /// <summary>Default opening hours (per-building override with the gizmo). 0~24 = always.</summary>
        public IntRange hours = new IntRange(0, 24);
        /// <summary>Traits that must hold right now (dynamic traits like SnowNow).</summary>
        public List<MapTraitDef> needsTrait = new List<MapTraitDef>();
    }

    /// <summary>The site of the core building: a radius and the cells it needs in it (S6 §4.4: no zones, building + radius).</summary>
    public class AttractionSite
    {
        public int radius = 6;
        public List<SiteNeed> need = new List<SiteNeed>();
        /// <summary>The core must stand under the open sky.</summary>
        public bool unroofed = true;
        /// <summary>The needs also count as met while this thing (a vanilla steam geyser) stands within <see cref="nearRadius"/> cells of the core (hot spring bath).</summary>
        public ThingDef orNear;
        public int nearRadius = 6;
    }

    /// <summary>At least <see cref="min"/> cells of any of <see cref="kinds"/> within the site radius (reachable from the core).</summary>
    public class SiteNeed
    {
        /// <summary>Flags, written as a list in XML (&lt;kinds&gt;&lt;li&gt;Sand&lt;/li&gt;&lt;/kinds&gt;): vanilla parses a [Flags] enum from &lt;li&gt; items.</summary>
        public TerrainKind kinds;
        public int min = 1;
        public TerrainKind Mask => kinds;
        public bool Has(TerrainKind k) => (Mask & k) != 0;
    }

    public class AttractionVisit
    {
        public VisitMode mode = VisitMode.Watch;
        /// <summary>Length of one visit in ticks.</summary>
        public IntRange ticks = new IntRange(1500, 2500);
        /// <summary>Pawns on the site at once (guests and colonists).</summary>
        public int capacity = 4;
        /// <summary>Guest satisfaction for a full visit, plus <see cref="scenery"/> × the beauty of the surroundings (0..1).</summary>
        public float satisfaction = 0.05f, scenery = 0.03f;
        public bool colonistsToo = true;
        /// <summary>Mood memory for guests and colonists after a visit (default: the theme's "enjoyed our …" thought).</summary>
        public ThoughtDef thought;
        /// <summary>Joy kind gained by colonists (default HH_Attraction).</summary>
        public JoyKindDef joyKind;
        public float joyGainRate = 1f;
        /// <summary>Wander/Swim: number of stops, ticks at each stop.</summary>
        public int stops = 4;
        public IntRange stopTicks = new IntRange(180, 360);
        /// <summary>Wander: at each stop throw this fleck at another visitor on the site (snowballs).</summary>
        public FleckDef throwFleck;
        /// <summary>At the end of the visit: a fleck at the core (photo flash).</summary>
        public FleckDef finishFleck;
        /// <summary>After the visit: this share of the food need is used up (swimming makes hungry), and of the hygiene need (Dubs Bad Hygiene) when present.</summary>
        public float hungerNudge, hygieneNudge;
        /// <summary>Guests "study" here: each finished guest visit adds research (setting attr.researchPerVisit, capped per day).</summary>
        public bool study;
        /// <summary>The visitor stands facing the core (Watch/Interact) instead of a random direction.</summary>
        public bool faceCore = true;
        /// <summary>Night-only or group visits are just open rules and capacities; kept for content agents' notes.</summary>
        public bool group;
    }

    public class AttractionPrice
    {
        public int silver;
        /// <summary>Reference price for the price sense (default: the price).</summary>
        public int reference = -1;
        public PricePer per = PricePer.Visit;
    }

    public class AttractionStaff
    {
        public WorkTypeDef workType;
        /// <summary>Extra price share while a colonist is on duty at the site (lifeguard +30 %, guide +40 %).</summary>
        public float priceBonus = 0.3f;
        /// <summary>Label of the duty ("lifeguard").</summary>
        public string label = "attendant";
        /// <summary>Closed for guests without staff on duty.</summary>
        public bool required;
    }
}
