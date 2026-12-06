// SPDX-License-Identifier: MIT
using System;
using Verse;

namespace Hearth.City
{
    /// <summary>
    /// Price perception for city services (KONZEPT 6.1). Since 1.4.0 the math lives in the shared contract <see cref="PriceSense"/>; this
    /// class keeps the old entry points (same results: the tolerance factor is city.priceTolerance).
    /// </summary>
    public static class CityPricing
    {
        public static double Tolerance(int wealth) => PriceSense.Tolerance(wealth);

        /// <summary>Tolerance including the difficulty-dependent setting.</summary>
        public static double EffectiveTolerance(GuestInfo gi) => PriceSense.EffectiveTolerance(gi, HSettings.Get(CitySettings.PriceTolerance));

        /// <summary>Fixed noise of +-10 % per (guest, service), so one guest always judges one price the same way.</summary>
        public static double Noise(Pawn p, string key) => PriceSense.Noise(p, key);

        public static double Sigmoid(double x) => PriceSense.Sigmoid(x);

        public static double BuyChance(Pawn guest, GuestInfo gi, Money price, Money reference, string key, double q = 1.0)
            => PriceSense.BuyChance(guest, gi, price, reference, key, q, HSettings.Get(CitySettings.PriceTolerance));

        public static double Rho(GuestInfo gi, Money price, Money reference, double q = 1.0)
            => PriceSense.Rho(gi, price, reference, q, HSettings.Get(CitySettings.PriceTolerance));

        /// <summary>Price thought in mood points after rho (KONZEPT 6.1); 0 means nothing notable. 1 point is 0.02 satisfaction.</summary>
        public static int PricePoints(double rho) => PriceSense.PricePoints(rho);

        public static string PriceLabel(double rho) => PriceSense.PriceLabel(rho);

        public const float PointsToSatisfaction = PriceSense.PointsToSatisfaction;

        /// <summary>Adds the price thought (if any) to the guest's satisfaction.</summary>
        public static void ApplyPriceThought(Pawn guest, GuestInfo gi, Money price, Money reference, string service, double q = 1.0)
            => PriceSense.ApplyPriceThought(guest, gi, price, reference, service, q, HSettings.Get(CitySettings.PriceTolerance));
    }
}
