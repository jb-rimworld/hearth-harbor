// SPDX-License-Identifier: MIT
using Verse;

namespace Hearth.Attractions
{
    /// <summary>Settings of the Attractions module (S6 §6.3). Key prefix: attr.</summary>
    public static class AttrSettings
    {
        public const string DesireScale = "attr.desireScale";
        public const string PriceFactor = "attr.priceFactor";
        public const string PriceTolerance = "attr.priceTolerance";
        public const string CooldownHours = "attr.cooldownHours";
        public const string WeatherMatters = "attr.weatherMatters";
        public const string DayTrips = "attr.dayTrips";
        public const string Hints = "attr.hints";
        public const string ShowAll = "attr.showAll";
        public const string ColonistsUse = "attr.colonistsUse";
        public const string ResearchPerVisit = "attr.researchPerVisit";

        const ModuleId M = ModuleId.Attractions;

        public static void Register()
        {
            HSettings.Float(M, "General", PriceFactor, 1f, 0.25f, 4f, "Attraction prices",
                "Multiplies the price of every attraction (each attraction's building can still set its own factor).",
                hardMin: 0f, hardMax: 20f, tiers: new[] { 1.4f, 1.15f, 1.05f, 1.0f, 0.95f, 0.85f, 0.6f });
            HSettings.Float(M, "General", PriceTolerance, 1f, 0.5f, 3f, "Guest price tolerance (attractions)",
                "How much guests accept to pay for attractions compared with the reference price. Follows the difficulty slider; 1 = standard.",
                hardMin: 0.2f, hardMax: 10f, tiers: new[] { 3.0f, 1.3f, 1.15f, 1.0f, 0.9f, 0.8f, 0.65f });
            HSettings.Float(M, "General", DesireScale, 1f, 0.2f, 3f, "Guest interest in attractions",
                "Scales how strongly guests want to visit attractions. 0 = never.", nerd: true, hardMin: 0f, hardMax: 10f);
            HSettings.Int(M, "General", CooldownHours, 4, 0, 48, "Hours between visits per guest",
                "A guest visits the same attraction at most once in this time.", hardMin: 0, hardMax: 480);
            HSettings.Bool(M, "General", WeatherMatters, true, "Weather and season matter",
                "Attractions close in rain, cold or heat as their rules say. Off: only the opening hours count.");
            HSettings.Bool(M, "General", DayTrips, true, "Attractions draw day trips",
                "Built attractions are a reason for day tourists to come (needs the day-trip pace of the Inn).");
            HSettings.Bool(M, "General", ColonistsUse, true, "Colonists use attractions",
                "Colonists use built attractions as free recreation when nobody pays for the place.");
            HSettings.Bool(M, "General", Hints, true, "Map hint",
                "One message per map, after the first guests came, naming an attraction that fits the map.");
            HSettings.Int(M, "General", ResearchPerVisit, 15, 0, 100, "Research per study visit",
                "Research points a guest adds by visiting a study attraction (research station, dig site). Capped at four visits a day.", hardMin: 0, hardMax: 1000);
            HSettings.Bool(M, "General", ShowAll, false, "Show every attraction",
                "Shows attractions that do not fit the map in the architect menu and on the page (for testing and screenshots).", nerd: true);
        }

        public static float F(string key) => HSettings.Get(key);
        public static bool B(string key) => HSettings.GetBool(key);
        public static int Int(string key) => HSettings.GetInt(key);
        public static int CooldownTicks => HSettings.GetInt(CooldownHours) * 2500;
    }
}
