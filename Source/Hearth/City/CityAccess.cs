// SPDX-License-Identifier: MIT
using RimWorld;
using Verse;

namespace Hearth.City
{
    /// <summary>
    /// Who may use what (KONZEPT 7): the module must be on and the level open. Since 1.4.0 "open" comes from the shared unlock mode
    /// (<see cref="Unlocks"/>: research, tech level or the guest ladder); the old switch city.researchMode is no longer a setting.
    /// </summary>
    public static class CityAccess
    {
        public static bool ModuleOn => Modules.On(ModuleId.CityLife);

        static bool Done(ResearchProjectDef p) => p == null || Unlocks.IsOpen(p);

        /// <summary>Cinema, salon, gallery.</summary>
        public static bool Level1 => ModuleOn && Done(CityDefs.Research1);
        /// <summary>Taxi and personal security.</summary>
        public static bool Level2 => ModuleOn && Done(CityDefs.Research2);

        public static bool TaxiOn => Level2;
        public static bool SecurityOn => Level2 && CitySettings.B(CitySettings.SecurityOn);
    }
}
